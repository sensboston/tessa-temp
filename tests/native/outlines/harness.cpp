// Native reference for outline extraction: ccstruct/coutln.cpp, textord/scanedg.cpp and
// textord/edgloop.cpp (with crakedge.h). Everything is the real upstream code: block_edges turns
// a binary Pix inside a PDBLK into C_OUTLINEs and the harness dumps every outline and a set of
// derived results.
//
// Usage: harness BINARIZE_DIR CORPUS_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped.
//   CORPUS_DIR    the corpus; the source image <set>/<stem>.* is the grey source for the edge
//                 offsets (converted to 8 bits and written to OUT_DIR/grey/<set>__<stem>.pgm).
//   OUT_DIR       receives outlines-expected.txt, synthetic/<name>.pnm (the binary synthetic
//                 images), synthetic/<name>.pgm (their grey sources) and grey/*.pgm. The managed
//                 test reads the same image files, so no image decoder difference can matter.
//
// The expected file is a sequence of blocks. "I <key> <w> <h> <grey>" starts an image (key is the
// path of the binary image relative to its directory, grey is 1 when the grey source has the
// same size). "V <kind> <x0> <y0> <x1> <y1> <mode> <na> <pts> <nb> <pts>" starts a PDBLK variant
// (kind rect, poly or sides; mode full or digest) and the following lines are the results; in the
// digest mode they are replaced by one "D <count> <hash>" line. The managed test
// (tests/Tesseract.Managed.Tests/Textord/OutlinesDifferentialTests.cs) parses the V lines, builds
// the same PDBLK, repeats every operation on the port and must write the identical lines. The
// derived operations (nesting, rotations, offsets, rendering) are mirrored there: keep both files
// in step.
//
// Result lines of a variant:
//   L n                      outline count
//   O i ...                  one line per outline in list order: start, step count, the steps
//                            (digits 0-3, or h<hash> over 64 steps), bounding box, area,
//                            perimeter, outer_area, count_transitions(1), count_transitions(3),
//                            turn_direction, then hashes: sd (step_dir, position_at_index,
//                            chain_step), eg (grey edge offsets), eb (binary edge offsets),
//                            rn (render), ro (render_outline), rot (four quarter turns through
//                            the rotating constructor), dir (the DIR128 constructor), rev
//                            (reverse); "-" where an operation is skipped for size
//   P i parent lt gt wn      nesting by bounding box containment and operator<
//   T ...                    the nesting forest: area, perimeter, outer_area, IsLegallyNested
//   F hash, S ..., M hash    deep copy of the forest, RemoveSmallRecursive, move
// "FAKE" and "WALK" blocks test FakeOutline and the constructor from DIR128 steps.
#include "coutln.h"
#include "crakedge.h"
#include "edgloop.h"
#include "image.h"
#include "mod128.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "rect.h"
#include "scanedg.h"

#include <allheaders.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
constexpr int kMaxFullSteps = 64;
constexpr int kMaxTransformSteps = 4000;
constexpr int kMaxRenderArea = 40000;
constexpr int kMaxNestingOutlines = 20000;

struct Rng {
  uint64_t state;
  uint32_t next() {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
  }
  int ri(int n) {
    return static_cast<int>(next() % static_cast<uint32_t>(n));
  }
  int range(int lo, int hi) {
    return lo + ri(hi - lo + 1);
  }
};

void mix(uint64_t &h, int64_t v) {
  h ^= static_cast<uint64_t>(v);
  h *= UINT64_C(1099511628211);
}

uint32_t fbits(float f) {
  uint32_t v;
  std::memcpy(&v, &f, 4);
  return v;
}

std::string hex64(uint64_t v) {
  char buf[24];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

typedef std::vector<std::pair<int, int>> Pts;

struct Variant {
  std::string kind; // rect, poly, sides
  int x0, y0, x1, y1;
  bool full;
  Pts a; // polygon vertices or left side
  Pts b; // right side
};

ICOORDELT_LIST *make_list(const Pts &p) {
  auto *list = new ICOORDELT_LIST;
  ICOORDELT_IT it(list);
  for (const auto &v : p) {
    it.add_to_end(new ICOORDELT(static_cast<TDimension>(v.first), static_cast<TDimension>(v.second)));
  }
  return list;
}

std::string pts_text(const Pts &p) {
  std::ostringstream s;
  s << p.size();
  for (const auto &v : p) {
    s << ' ' << v.first << ' ' << v.second;
  }
  return s.str();
}

// ---- hashes of outlines ---------------------------------------------------------------------

std::string steps_text(C_OUTLINE *o) {
  int n = o->pathlength();
  if (n == 0) {
    return "-";
  }
  if (n <= kMaxFullSteps) {
    std::string s;
    for (int i = 0; i < n; ++i) {
      s += static_cast<char>('0' + o->chain_code(i));
    }
    return s;
  }
  uint64_t h = kBasis;
  for (int i = 0; i < n; ++i) {
    mix(h, o->chain_code(i));
  }
  return "h" + hex64(h);
}

uint64_t outline_hash(C_OUTLINE *o) {
  uint64_t h = kBasis;
  mix(h, o->pathlength());
  mix(h, o->start_pos().x());
  mix(h, o->start_pos().y());
  TBOX b = o->bounding_box();
  mix(h, b.left());
  mix(h, b.bottom());
  mix(h, b.right());
  mix(h, b.top());
  for (int i = 0; i < o->pathlength(); ++i) {
    mix(h, o->chain_code(i));
  }
  return h;
}

uint64_t step_hash(C_OUTLINE *o) {
  uint64_t h = kBasis;
  int n = o->pathlength();
  for (int i = 0; i < n; ++i) {
    mix(h, o->step_dir(i).get_dir());
    mix(h, o->chain_step(o->chain_code(i)).x());
    mix(h, o->chain_step(o->chain_code(i)).y());
  }
  int samples[4] = {0, n / 3, n / 2, n - 1};
  for (int s : samples) {
    if (s >= 0 && s < n) {
      ICOORD p = o->position_at_index(s);
      mix(h, p.x());
      mix(h, p.y());
    }
  }
  return h;
}

uint64_t offsets_hash(C_OUTLINE *o) {
  uint64_t h = kBasis;
  ICOORD pos = o->start_pos();
  for (int s = 0; s < o->pathlength(); ++s) {
    mix(h, o->edge_strength_at_index(s));
    mix(h, o->direction_at_index(s));
    FCOORD f = o->sub_pixel_pos_at_index(pos, s);
    mix(h, fbits(f.x()));
    mix(h, fbits(f.y()));
    pos += o->step(s);
  }
  return h;
}

uint64_t pix_hash(Pix *pix) {
  uint64_t h = kBasis;
  int w = pixGetWidth(pix);
  int hh = pixGetHeight(pix);
  for (int y = 0; y < hh; ++y) {
    for (int x = 0; x < w; ++x) {
      l_uint32 v;
      pixGetPixel(pix, x, y, &v);
      mix(h, v);
    }
  }
  return h;
}

C_OUTLINE *copy_outline(C_OUTLINE *o) {
  return C_OUTLINE::deep_copy(o);
}

// ---- one outline line -----------------------------------------------------------------------

std::string outline_line(int i, C_OUTLINE *o, Pix *grey) {
  std::ostringstream s;
  TBOX b = o->bounding_box();
  int len = o->pathlength();
  s << "O " << i << ' ' << o->start_pos().x() << ' ' << o->start_pos().y() << ' ' << len << ' '
    << steps_text(o) << ' ' << b.left() << ' ' << b.bottom() << ' ' << b.right() << ' ' << b.top()
    << ' ' << o->area() << ' ' << o->perimeter() << ' ' << o->outer_area() << ' '
    << o->count_transitions(1) << ' ' << o->count_transitions(3) << ' ' << o->turn_direction();
  s << " sd:" << hex64(step_hash(o));
  bool inverse = o->outer_area() < 0;
  if (grey != nullptr) {
    C_OUTLINE *c = copy_outline(o);
    c->set_flag(COUT_INVERSE, inverse);
    Image img(grey);
    c->ComputeEdgeOffsets(96 + 32 * (i % 3), img);
    s << " eg:" << hex64(offsets_hash(c));
    delete c;
  } else {
    s << " eg:-";
  }
  {
    C_OUTLINE *c = copy_outline(o);
    c->ComputeBinaryOffsets();
    s << " eb:" << hex64(offsets_hash(c));
    delete c;
  }
  int rw = b.width() + 2;
  int rh = b.height() + 2;
  if (rw * rh <= kMaxRenderArea) {
    Pix *p1 = pixCreate(rw, rh, 1);
    Image i1(p1);
    o->render(b.left() - 1, b.top() + 1, i1);
    s << " rn:" << hex64(pix_hash(p1));
    pixDestroy(&p1);
    Pix *p2 = pixCreate(rw, rh, 1);
    Image i2(p2);
    o->render_outline(b.left() - 1, b.top() + 1, i2);
    s << " ro:" << hex64(pix_hash(p2));
    pixDestroy(&p2);
  } else {
    s << " rn:- ro:-";
  }
  if (len <= kMaxTransformSteps) {
    uint64_t h = kBasis;
    FCOORD rots[4] = {FCOORD(0.0f, 1.0f), FCOORD(-1.0f, 0.0f), FCOORD(0.0f, -1.0f),
                      FCOORD(1.0f, 0.0f)};
    for (const FCOORD &r : rots) {
      C_OUTLINE rotated(o, r);
      mix(h, outline_hash(&rotated));
    }
    s << " rot:" << hex64(h);
    std::vector<DIR128> dirs(len);
    for (int k = 0; k < len; ++k) {
      dirs[k] = DIR128(static_cast<int16_t>(o->chain_code(k) << 5));
    }
    C_OUTLINE built(o->start_pos(), dirs.data(), static_cast<int16_t>(len));
    s << " dir:" << hex64(outline_hash(&built));
    C_OUTLINE *c = copy_outline(o);
    c->reverse();
    uint64_t hr = outline_hash(c);
    mix(hr, c->area());
    mix(hr, c->outer_area());
    s << " rev:" << hex64(hr);
    delete c;
  } else {
    s << " rot:- dir:- rev:-";
  }
  return s.str();
}

// ---- nesting and forest ---------------------------------------------------------------------

void tree_hash(C_OUTLINE *o, uint64_t &h, int depth, int &nodes, int &maxdepth) {
  ++nodes;
  maxdepth = std::max(maxdepth, depth);
  mix(h, outline_hash(o));
  mix(h, o->area());
  C_OUTLINE_IT it(o->child());
  int children = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++children;
  }
  mix(h, children);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    tree_hash(it.data(), h, depth + 1, nodes, maxdepth);
  }
}

void forest_hash(C_OUTLINE_LIST *roots, uint64_t &h, int &nodes) {
  C_OUTLINE_IT it(roots);
  int maxdepth = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    tree_hash(it.data(), h, 0, nodes, maxdepth);
  }
}

// ---- one PDBLK variant ----------------------------------------------------------------------

void run_variant(std::ostream &out, Pix *bin, Pix *grey, const Variant &v) {
  out << "V " << v.kind << ' ' << v.x0 << ' ' << v.y0 << ' ' << v.x1 << ' ' << v.y1 << ' '
      << (v.full ? "full" : "digest") << ' ' << pts_text(v.a) << ' ' << pts_text(v.b) << '\n';
  PDBLK blk(static_cast<TDimension>(v.x0), static_cast<TDimension>(v.y0),
            static_cast<TDimension>(v.x1), static_cast<TDimension>(v.y1));
  if (v.kind == "poly") {
    blk.set_poly_block(new POLY_BLOCK(make_list(v.a), PT_FLOWING_TEXT));
  } else if (v.kind == "sides") {
    blk.set_sides(make_list(v.a), make_list(v.b));
  }
  C_OUTLINE_LIST list;
  C_OUTLINE_IT it(&list);
  Image img(bin);
  block_edges(img, &blk, &it);

  std::vector<C_OUTLINE *> outs;
  it.move_to_first();
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    outs.push_back(it.data());
  }
  int n = static_cast<int>(outs.size());

  std::vector<std::string> lines;
  lines.push_back("L " + std::to_string(n));
  for (int i = 0; i < n; ++i) {
    if (v.full) {
      lines.push_back(outline_line(i, outs[i], grey));
    } else {
      std::ostringstream s;
      TBOX b = outs[i]->bounding_box();
      s << "O " << i << ' ' << outs[i]->start_pos().x() << ' ' << outs[i]->start_pos().y() << ' '
        << outs[i]->pathlength() << ' ' << steps_text(outs[i]) << ' ' << b.left() << ' '
        << b.bottom() << ' ' << b.right() << ' ' << b.top() << ' ' << outs[i]->area() << ' '
        << outs[i]->perimeter() << ' ' << outs[i]->outer_area();
      lines.push_back(s.str());
    }
  }

  if (v.full) {
    if (n > kMaxNestingOutlines) {
      lines.push_back("N skipped");
    } else {
      std::vector<int> parent(n, -1);
      for (int i = 0; i < n; ++i) {
        TBOX bi = outs[i]->bounding_box();
        int best_area = 0;
        for (int j = 0; j < n; ++j) {
          if (j == i) {
            continue;
          }
          TBOX bj = outs[j]->bounding_box();
          if (bj.contains(bi) && *outs[i] < *outs[j]) {
            int a = bj.area();
            if (parent[i] < 0 || a < best_area) {
              parent[i] = j;
              best_area = a;
            }
          }
        }
        std::string lt;
        for (int k = 1; k <= 8; ++k) {
          int j = i + k;
          if (j < n) {
            lt += (*outs[i] < *outs[j]) ? '1' : '0';
            lt += (*outs[i] > *outs[j]) ? '1' : '0';
          }
        }
        int wn = n > 1 ? outs[i]->winding_number(outs[(i + 1) % n]->start_pos()) : 0;
        std::ostringstream s;
        s << "P " << i << ' ' << parent[i] << ' ' << (lt.empty() ? "-" : lt) << ' ' << wn;
        lines.push_back(s.str());
      }
      std::vector<C_OUTLINE *> copies(n);
      for (int i = 0; i < n; ++i) {
        copies[i] = copy_outline(outs[i]);
      }
      C_OUTLINE_LIST roots;
      C_OUTLINE_IT root_it(&roots);
      for (int i = 0; i < n; ++i) {
        if (parent[i] >= 0) {
          C_OUTLINE_IT child_it(copies[parent[i]]->child());
          child_it.add_to_end(copies[i]);
        } else {
          root_it.add_to_end(copies[i]);
        }
      }
      int ri = 0;
      C_OUTLINE_IT t_it(&roots);
      for (t_it.mark_cycle_pt(); !t_it.cycled_list(); t_it.forward()) {
        C_OUTLINE *r = t_it.data();
        uint64_t h = kBasis;
        int nodes = 0;
        int maxdepth = 0;
        tree_hash(r, h, 0, nodes, maxdepth);
        std::ostringstream s;
        s << "T " << ri++ << ' ' << r->area() << ' ' << r->perimeter() << ' ' << r->outer_area()
          << ' ' << (r->IsLegallyNested() ? 1 : 0) << ' ' << nodes << ' ' << maxdepth << ' '
          << hex64(h);
        lines.push_back(s.str());
      }
      // Deep copy of the forest (operator=), then RemoveSmallRecursive, then move.
      C_OUTLINE_LIST roots2;
      C_OUTLINE_IT r2_it(&roots2);
      for (t_it.mark_cycle_pt(); !t_it.cycled_list(); t_it.forward()) {
        r2_it.add_to_end(C_OUTLINE::deep_copy(t_it.data()));
      }
      {
        uint64_t h = kBasis;
        int nodes = 0;
        forest_hash(&roots2, h, nodes);
        lines.push_back("F " + std::to_string(nodes) + " " + hex64(h));
      }
      C_OUTLINE_IT small_it(&roots2);
      for (small_it.mark_cycle_pt(); !small_it.cycled_list(); small_it.forward()) {
        small_it.data()->RemoveSmallRecursive(3, &small_it);
      }
      {
        uint64_t h = kBasis;
        int nodes = 0;
        forest_hash(&roots2, h, nodes);
        int nroots = roots2.length();
        lines.push_back("S " + std::to_string(nroots) + " " + std::to_string(nodes) + " " +
                        hex64(h));
      }
      for (small_it.mark_cycle_pt(); !small_it.cycled_list(); small_it.forward()) {
        small_it.data()->move(ICOORD(7, -3));
      }
      {
        uint64_t h = kBasis;
        int nodes = 0;
        forest_hash(&roots2, h, nodes);
        lines.push_back("M " + std::to_string(nodes) + " " + hex64(h));
      }
    }
  }

  if (v.full) {
    for (const std::string &l : lines) {
      out << l << '\n';
    }
  } else {
    uint64_t h = kBasis;
    for (const std::string &l : lines) {
      for (char c : l) {
        mix(h, static_cast<unsigned char>(c));
      }
      mix(h, '\n');
    }
    out << "D " << lines.size() << ' ' << hex64(h) << '\n';
  }
}

// ---- variants of one image ------------------------------------------------------------------

std::vector<Variant> make_variants(int w, int h, bool all_full) {
  std::vector<Variant> vs;
  Variant whole{"rect", 0, 0, w, h, true, {}, {}};
  vs.push_back(whole);
  if (w < 12 || h < 12) {
    return vs;
  }
  int sx0 = w / 7;
  int sy0 = h / 9;
  int sx1 = w - w / 5;
  int sy1 = h - h / 6;
  vs.push_back(Variant{"rect", sx0, sy0, sx1, sy1, all_full, {}, {}});
  int a = w / 10;
  int b = h / 10;
  int c = w - w / 10;
  int d = h - h / 10;
  int ww = c - a;
  int hh = d - b;
  int cx = (a + c) / 2;
  int cy = (b + d) / 2;
  Pts diamond = {{cx, b}, {c, cy}, {cx, d}, {a, cy}};
  vs.push_back(Variant{"poly", a, b, c, d, all_full, diamond, {}});
  Pts cshape = {{a, b},
                {c, b},
                {c, b + hh / 3},
                {a + ww / 3, b + hh / 3},
                {a + ww / 3, d - hh / 3},
                {c, d - hh / 3},
                {c, d},
                {a, d}};
  vs.push_back(Variant{"poly", a, b, c, d, all_full, cshape, {}});
  Pts left = {{a + ww / 6, b}, {a, b + hh / 2}, {a + ww / 8, d}};
  Pts right = {{c - ww / 8, b}, {c, b + hh / 3}, {c - ww / 6, d}};
  vs.push_back(Variant{"sides", a, b, c, d, all_full, left, right});
  return vs;
}

// ---- synthetic images -----------------------------------------------------------------------

struct Synthetic {
  std::string name;
  Pix *bin;
};

Pix *blank(int w, int h) {
  return pixCreate(w, h, 1);
}

void set(Pix *p, int x, int y) {
  if (x >= 0 && y >= 0 && x < pixGetWidth(p) && y < pixGetHeight(p)) {
    pixSetPixel(p, x, y, 1);
  }
}

void clear(Pix *p, int x, int y) {
  if (x >= 0 && y >= 0 && x < pixGetWidth(p) && y < pixGetHeight(p)) {
    pixSetPixel(p, x, y, 0);
  }
}

void fill_rect(Pix *p, int x0, int y0, int x1, int y1, bool value) {
  for (int y = y0; y < y1; ++y) {
    for (int x = x0; x < x1; ++x) {
      if (value) {
        set(p, x, y);
      } else {
        clear(p, x, y);
      }
    }
  }
}

void frame(Pix *p, int x0, int y0, int x1, int y1) {
  fill_rect(p, x0, y0, x1, y1, true);
  fill_rect(p, x0 + 1, y0 + 1, x1 - 1, y1 - 1, false);
}

Pix *noise(int w, int h, int percent, uint64_t seed) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  for (int y = 0; y < h; ++y) {
    for (int x = 0; x < w; ++x) {
      if (g.ri(100) < percent) {
        set(p, x, y);
      }
    }
  }
  return p;
}

Pix *blobs(int w, int h, int count, uint64_t seed) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x7654321)};
  g.next();
  g.next();
  for (int i = 0; i < count; ++i) {
    int x0 = g.range(0, w - 1);
    int y0 = g.range(0, h - 1);
    int bw = g.range(1, std::max(1, w / 4));
    int bh = g.range(1, std::max(1, h / 4));
    bool value = g.ri(4) != 0;
    fill_rect(p, x0, y0, x0 + bw, y0 + bh, value);
  }
  return p;
}

// A snake of one pixel lines: one long outline.
Pix *snake(int w, int h) {
  Pix *p = blank(w, h);
  for (int y = 0; y < h; y += 2) {
    fill_rect(p, 0, y, w - 1, y + 1, true);
    if (y + 2 < h) {
      int x = ((y / 2) % 2 == 0) ? w - 2 : 0;
      set(p, x, y + 1);
    }
  }
  return p;
}

std::vector<Synthetic> make_synthetic() {
  std::vector<Synthetic> v;
  auto add = [&v](const std::string &name, Pix *p) { v.push_back({name, p}); };
  // Empty and all black.
  add("empty_1x1", blank(1, 1));
  add("empty_5x5", blank(5, 5));
  add("empty_33x17", blank(33, 17));
  for (auto size : std::vector<std::pair<int, int>>{{1, 1}, {7, 3}, {40, 40}, {33, 5}, {64, 64}}) {
    Pix *p = blank(size.first, size.second);
    fill_rect(p, 0, 0, size.first, size.second, true);
    add("black_" + std::to_string(size.first) + "x" + std::to_string(size.second), p);
  }
  // Single pixels: centre, corners, edges.
  {
    std::vector<std::pair<int, int>> spots = {{5, 5}, {0, 0}, {10, 0}, {0, 8}, {10, 8}, {5, 0},
                                              {5, 8}, {0, 4}, {10, 4}};
    int k = 0;
    for (auto s : spots) {
      Pix *p = blank(11, 9);
      set(p, s.first, s.second);
      add("pixel_" + std::to_string(k++), p);
    }
    Pix *p = blank(40, 20);
    set(p, 3, 3);
    set(p, 30, 3);
    set(p, 30, 17);
    set(p, 39, 19);
    set(p, 17, 10);
    add("pixels_scattered", p);
  }
  // Diagonal contacts (8 vs 4 connection).
  {
    Pix *p = blank(12, 12);
    for (int i = 0; i < 12; ++i) {
      set(p, i, i);
    }
    add("diagonal", p);
    Pix *q = blank(16, 16);
    for (int y = 0; y < 16; ++y) {
      for (int x = 0; x < 16; ++x) {
        if (((x + y) & 1) == 0) {
          set(q, x, y);
        }
      }
    }
    add("checker", q);
    Pix *r = blank(20, 20);
    for (int y = 0; y < 20; y += 3) {
      for (int x = 0; x < 20; x += 3) {
        set(r, x, y);
        set(r, x + 1, y + 1);
      }
    }
    add("diag_pairs", r);
  }
  // Holes.
  {
    Pix *p = blank(14, 14);
    fill_rect(p, 1, 1, 13, 13, true);
    clear(p, 6, 6);
    add("hole_1", p);
    Pix *q = blank(20, 14);
    fill_rect(q, 1, 1, 19, 13, true);
    fill_rect(q, 3, 3, 5, 5, false);
    fill_rect(q, 8, 4, 12, 9, false);
    clear(q, 16, 10);
    add("holes_multi", q);
    Pix *r = blank(15, 15);
    fill_rect(r, 0, 0, 15, 15, true);
    fill_rect(r, 2, 2, 13, 13, false);
    fill_rect(r, 5, 5, 10, 10, true);
    clear(r, 7, 7);
    add("hole_in_island", r);
  }
  // Nested rings, with and without gaps.
  {
    Pix *p = blank(61, 61);
    for (int k = 0; k < 4; ++k) {
      frame(p, 2 + 8 * k, 2 + 8 * k, 59 - 8 * k, 59 - 8 * k);
    }
    add("rings_4", p);
    Pix *q = blank(61, 61);
    for (int k = 0; k < 4; ++k) {
      frame(q, 2 + 8 * k, 2 + 8 * k, 59 - 8 * k, 59 - 8 * k);
    }
    clear(q, 2, 30);
    clear(q, 10, 20);
    add("rings_gaps", q);
    Pix *r = blank(33, 33);
    for (int k = 0; k < 3; ++k) {
      frame(r, 1 + 4 * k, 1 + 4 * k, 32 - 4 * k, 32 - 4 * k);
    }
    set(r, 16, 16);
    add("rings_centre", r);
  }
  // Touching the borders.
  {
    Pix *p = blank(30, 20);
    fill_rect(p, 0, 0, 30, 20, true);
    fill_rect(p, 5, 5, 25, 15, false);
    add("frame_border", p);
    Pix *q = blank(30, 20);
    fill_rect(q, 0, 0, 7, 5, true);
    fill_rect(q, 23, 0, 30, 5, true);
    fill_rect(q, 0, 15, 7, 20, true);
    fill_rect(q, 23, 15, 30, 20, true);
    add("corners", q);
    Pix *r = blank(31, 21);
    fill_rect(r, 0, 8, 31, 12, true);
    fill_rect(r, 13, 0, 18, 21, true);
    add("cross_border", r);
    Pix *s = blank(65, 9);
    fill_rect(s, 0, 0, 65, 1, true);
    fill_rect(s, 0, 8, 65, 9, true);
    add("lines_top_bottom", s);
  }
  // Odd widths around the 32 bit word boundary.
  for (int w : {31, 32, 33, 63, 64, 65}) {
    add("noise_w" + std::to_string(w), noise(w, 23, 45, 100 + w));
  }
  // Random images.
  {
    uint64_t seed = 1;
    for (int percent : {5, 20, 50, 80, 95}) {
      for (auto size : std::vector<std::pair<int, int>>{{17, 13}, {64, 48}, {200, 150}}) {
        add("noise_" + std::to_string(percent) + "_" + std::to_string(size.first),
            noise(size.first, size.second, percent, seed++));
      }
    }
    for (int i = 0; i < 6; ++i) {
      add("blobs_" + std::to_string(i), blobs(120 + 17 * i, 90 + 11 * i, 12 + 5 * i, 50 + i));
    }
  }
  // Long outlines: one below and one above C_OUTLINE::kMaxOutlineLength.
  add("snake_100x100", snake(100, 100));
  add("snake_300x200", snake(300, 200));
  add("line_h", [] {
    Pix *p = blank(300, 5);
    fill_rect(p, 0, 2, 300, 3, true);
    return p;
  }());
  add("line_v", [] {
    Pix *p = blank(9, 200);
    fill_rect(p, 4, 0, 5, 200, true);
    return p;
  }());
  return v;
}

Pix *make_grey(Pix *bin, uint64_t seed) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  Pix *g = pixCreate(w, h, 8);
  Rng r{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0xABCDEF)};
  r.next();
  r.next();
  for (int y = 0; y < h; ++y) {
    for (int x = 0; x < w; ++x) {
      int sum = 0;
      for (int dy = -1; dy <= 1; ++dy) {
        for (int dx = -1; dx <= 1; ++dx) {
          int xx = std::min(std::max(x + dx, 0), w - 1);
          int yy = std::min(std::max(y + dy, 0), h - 1);
          l_uint32 v;
          pixGetPixel(bin, xx, yy, &v);
          sum += v ? 10 : 240;
        }
      }
      int value = sum / 9 + r.range(-6, 6);
      value = std::min(std::max(value, 0), 255);
      pixSetPixel(g, x, y, static_cast<l_uint32>(value));
    }
  }
  return g;
}

// ---- FakeOutline and the DIR128 constructor ----------------------------------------------------

void run_fake(std::ostream &out) {
  out << "FAKE\n";
  std::vector<TBOX> boxes = {TBOX(0, 0, 10, 10), TBOX(2, 2, 6, 6), TBOX(5, 5, 20, 8),
                             TBOX(30, 30, 31, 31), TBOX(1, 1, 9, 9)};
  C_OUTLINE_LIST list;
  for (const TBOX &b : boxes) {
    C_OUTLINE::FakeOutline(b, &list);
  }
  std::vector<C_OUTLINE *> outs;
  C_OUTLINE_IT it(&list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    outs.push_back(it.data());
  }
  for (size_t i = 0; i < outs.size(); ++i) {
    C_OUTLINE *o = outs[i];
    TBOX b = o->bounding_box();
    std::ostringstream s;
    s << "K " << i << ' ' << b.left() << ' ' << b.bottom() << ' ' << b.right() << ' ' << b.top()
      << ' ' << o->pathlength() << ' ' << o->area() << ' ' << o->perimeter() << ' '
      << o->outer_area() << ' ' << o->count_transitions(1) << ' ' << o->turn_direction() << ' '
      << (o->IsLegallyNested() ? 1 : 0) << ' ' << o->start_pos().x() << ' ' << o->start_pos().y();
    for (size_t j = 0; j < outs.size(); ++j) {
      s << ((*o < *outs[j]) ? 1 : 0);
    }
    out << s.str() << '\n';
  }
}

void run_walks(std::ostream &out) {
  out << "WALK\n";
  for (int k = 0; k < 300; ++k) {
    Rng g{static_cast<uint64_t>(k + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x5555)};
    g.next();
    g.next();
    int w = g.range(1, 6);
    int h = g.range(1, 6);
    std::vector<int> dirs;
    for (int i = 0; i < h; ++i) {
      dirs.push_back(3);
    }
    for (int i = 0; i < w; ++i) {
      dirs.push_back(0);
    }
    for (int i = 0; i < h; ++i) {
      dirs.push_back(1);
    }
    for (int i = 0; i < w; ++i) {
      dirs.push_back(2);
    }
    int spikes = g.range(0, 4);
    for (int i = 0; i < spikes; ++i) {
      int at = g.range(0, static_cast<int>(dirs.size()));
      int d = g.range(0, 3);
      dirs.insert(dirs.begin() + at, {d, (d + 2) % 4});
    }
    int shift = g.range(0, static_cast<int>(dirs.size()) - 1);
    std::rotate(dirs.begin(), dirs.begin() + shift, dirs.end());
    int start_x = g.range(10, 100);
    int start_y = g.range(10, 100);
    ICOORD start(static_cast<TDimension>(start_x), static_cast<TDimension>(start_y));
    std::vector<DIR128> steps(dirs.size());
    int dx = 0;
    int dy = 0;
    for (size_t i = 0; i < dirs.size(); ++i) {
      steps[i] = DIR128(static_cast<int16_t>(dirs[i] << 5));
      ICOORD st = C_OUTLINE::chain_step(dirs[i]);
      dx += st.x();
      dy += st.y();
    }
    if (dx != 0 || dy != 0) {
      out << "X " << k << '\n';
      continue;
    }
    C_OUTLINE o(start, steps.data(), static_cast<int16_t>(steps.size()));
    out << "W " << k << ' ' << steps.size() << ' ' << hex64(outline_hash(&o)) << ' ' << o.area()
        << ' ' << o.turn_direction() << '\n';
  }
}

// ---- driver -----------------------------------------------------------------------------------

void run_image(std::ostream &out, const std::string &key, Pix *bin, Pix *grey, bool all_full) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  out << "I " << key << ' ' << w << ' ' << h << ' ' << (grey != nullptr ? 1 : 0) << '\n';
  for (const Variant &v : make_variants(w, h, all_full)) {
    run_variant(out, bin, grey, v);
  }
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 4) {
    std::cerr << "usage: harness BINARIZE_DIR CORPUS_DIR OUT_DIR\n";
    return 1;
  }
  fs::path binarize = argv[1];
  fs::path corpus = argv[2];
  fs::path out_dir = argv[3];
  fs::create_directories(out_dir / "synthetic");
  fs::create_directories(out_dir / "grey");
  std::ofstream out(out_dir / "outlines-expected.txt");

  int images = 0;
  // Synthetic images first.
  std::vector<Synthetic> synthetic = make_synthetic();
  uint64_t seed = 1;
  for (Synthetic &s : synthetic) {
    Pix *grey = make_grey(s.bin, seed++);
    pixWrite((out_dir / "synthetic" / (s.name + ".pnm")).string().c_str(), s.bin, IFF_PNM);
    pixWrite((out_dir / "synthetic" / (s.name + ".pgm")).string().c_str(), grey, IFF_PNM);
    // Use the files as the managed side reads them.
    Pix *bin = pixRead((out_dir / "synthetic" / (s.name + ".pnm")).string().c_str());
    Pix *grey2 = pixRead((out_dir / "synthetic" / (s.name + ".pgm")).string().c_str());
    if (bin == nullptr || grey2 == nullptr || pixGetDepth(bin) != 1 || pixGetDepth(grey2) != 8) {
      std::cerr << "cannot reread synthetic image " << s.name << '\n';
      return 1;
    }
    run_image(out, "synthetic/" + s.name + ".pnm", bin, grey2, true);
    ++images;
    pixDestroy(&bin);
    pixDestroy(&grey2);
    pixDestroy(&grey);
    pixDestroy(&s.bin);
  }

  // Binarized corpus images.
  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &e : fs::directory_iterator(binarize)) {
      std::string name = e.path().filename().string();
      if (e.is_regular_file() && e.path().extension() == ".pnm" && name.rfind("rect__", 0) != 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    std::string base = name.substr(0, name.size() - 4);
    size_t p1 = base.find("__");
    size_t p2 = base.rfind("__");
    if (p1 == std::string::npos || p2 == p1) {
      continue;
    }
    std::string set = base.substr(0, p1);
    std::string stem = base.substr(p1 + 2, p2 - p1 - 2);
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    // Grey source: the corpus image of the same set and stem.
    std::string grey_name = set + "__" + stem + ".pgm";
    fs::path grey_path = out_dir / "grey" / grey_name;
    Pix *grey = nullptr;
    if (fs::exists(grey_path)) {
      grey = pixRead(grey_path.string().c_str());
    } else if (fs::exists(corpus / set)) {
      for (const auto &e : fs::directory_iterator(corpus / set)) {
        if (e.path().stem().string() == stem) {
          Pix *src = pixRead(e.path().string().c_str());
          if (src != nullptr) {
            Pix *g8 = pixConvertTo8(src, 0);
            pixDestroy(&src);
            if (g8 != nullptr) {
              pixWrite(grey_path.string().c_str(), g8, IFF_PNM);
              pixDestroy(&g8);
              grey = pixRead(grey_path.string().c_str());
            }
          }
          break;
        }
      }
    }
    if (grey != nullptr && (pixGetDepth(grey) != 8 || pixGetWidth(grey) != pixGetWidth(bin) ||
                            pixGetHeight(grey) != pixGetHeight(bin))) {
      pixDestroy(&grey);
    }
    run_image(out, "binarize/" + name, bin, grey, false);
    ++images;
    pixDestroy(&bin);
    if (grey != nullptr) {
      pixDestroy(&grey);
    }
  }

  run_fake(out);
  run_walks(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
