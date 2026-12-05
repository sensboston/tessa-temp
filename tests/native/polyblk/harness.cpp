// Native reference for ccstruct/polyblk.cpp and ccstruct/pdblock.cpp. Every operation calls the
// real upstream classes (POLY_BLOCK, PB_LINE_IT, PDBLK, BLOCK_RECT_IT, BLOCK_LINE_IT).
//
// Usage: harness OUTPUT_FILE SCENARIO_COUNT
//
// Each scenario writes one line: "S <n>", then the inputs (the polygons, the PDBLK boxes and side
// lists, the rotations and shifts), then " |" and the results. The managed test
// (tests/Tesseract.Managed.Tests/CCStruct/PolyBlkDifferentialTests.cs) parses the inputs of every
// line, repeats all operations on the managed port and must produce the identical line. The
// derived query points and the order of the output fields are mirrored there: keep both files in
// step.
//
// Polygons come from an LCG (the generator of tests/native/stdalgo): rectangles, convex polygons
// (integer hull), star-shaped concave polygons, L and U shapes, degenerate polygons (one point,
// two points, collinear, repeated vertices), self-touching polygons (bow tie, figure eight, spike)
// and random vertex soups, in five coordinate scales.
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "rect.h"

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

using namespace tesseract;

namespace {

struct Rng {
  uint64_t state;
  uint32_t next() {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
  }
  int ri(int n) { return static_cast<int>(next() % static_cast<uint32_t>(n)); }
  int range(int lo, int hi) { return lo + ri(hi - lo + 1); } // inclusive
};

typedef std::vector<std::pair<int, int>> Pts;

uint32_t fbits(float f) {
  uint32_t v;
  std::memcpy(&v, &f, 4);
  return v;
}

void mix(uint64_t &h, int64_t v) {
  h ^= static_cast<uint64_t>(v);
  h *= UINT64_C(1099511628211);
}

std::string hex64(uint64_t v) {
  char buf[24];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

struct Line {
  std::ostringstream s;
  void add(long long v) { s << ' ' << v; }
  void tag(const char *t) { s << ' ' << t; }
  void text(const std::string &t) { s << ' ' << t; }
};

// ---------------------------------------------------------------------------------------------
// Polygon generation.

int64_t cross(const std::pair<int, int> &o, const std::pair<int, int> &a,
              const std::pair<int, int> &b) {
  return static_cast<int64_t>(a.first - o.first) * (b.second - o.second) -
         static_cast<int64_t>(a.second - o.second) * (b.first - o.first);
}

Pts convex_hull(Pts p) {
  std::sort(p.begin(), p.end());
  p.erase(std::unique(p.begin(), p.end()), p.end());
  if (p.size() < 3) {
    return p;
  }
  Pts h(2 * p.size());
  size_t k = 0;
  for (size_t i = 0; i < p.size(); ++i) {
    while (k >= 2 && cross(h[k - 2], h[k - 1], p[i]) <= 0) {
      --k;
    }
    h[k++] = p[i];
  }
  for (size_t i = p.size() - 1, t = k + 1; i > 0; --i) {
    while (k >= t && cross(h[k - 2], h[k - 1], p[i - 1]) <= 0) {
      --k;
    }
    h[k++] = p[i - 1];
  }
  h.resize(k - 1);
  return h;
}

// Angular order around (cx, cy), then by distance: a star-shaped polygon.
Pts star_polygon(Rng &g, int cx, int cy, int r, int n) {
  Pts p;
  for (int i = 0; i < n; ++i) {
    int dx = g.range(-r, r);
    int dy = g.range(-r, r);
    if (dx == 0 && dy == 0) {
      dx = 1;
    }
    p.push_back({dx, dy});
  }
  std::sort(p.begin(), p.end(), [](const std::pair<int, int> &a, const std::pair<int, int> &b) {
    auto half = [](const std::pair<int, int> &v) { return (v.second > 0 || (v.second == 0 && v.first > 0)) ? 0 : 1; };
    if (half(a) != half(b)) {
      return half(a) < half(b);
    }
    int64_t c = static_cast<int64_t>(a.first) * b.second - static_cast<int64_t>(a.second) * b.first;
    if (c != 0) {
      return c > 0;
    }
    return static_cast<int64_t>(a.first) * a.first + static_cast<int64_t>(a.second) * a.second <
           static_cast<int64_t>(b.first) * b.first + static_cast<int64_t>(b.second) * b.second;
  });
  for (auto &v : p) {
    v.first += cx;
    v.second += cy;
  }
  return p;
}

const int kScales[5] = {6, 30, 100, 600, 3000};

Pts gen_polygon(Rng &g, int kind, int scale, int &box_ctor) {
  box_ctor = 0;
  int r = kScales[scale];
  int cx = g.range(-r, r);
  int cy = g.range(-r, r);
  int w = g.range(1, r);
  int h = g.range(1, r);
  Pts p;
  switch (kind) {
    case 0: { // axis-aligned rectangle
      p = {{cx, cy + h}, {cx, cy}, {cx + w, cy}, {cx + w, cy + h}};
      box_ctor = 1;
      break;
    }
    case 1: { // convex
      Pts raw;
      int n = g.range(3, 12);
      for (int i = 0; i < n; ++i) {
        raw.push_back({cx + g.range(-r, r), cy + g.range(-r, r)});
      }
      p = convex_hull(raw);
      break;
    }
    case 2: { // star-shaped concave
      p = star_polygon(g, cx, cy, r, g.range(3, 14));
      break;
    }
    case 3: { // L shape or U shape
      int t = g.range(1, std::max(1, std::min(w, h) / 2));
      if (g.ri(2) == 0) {
        p = {{cx, cy}, {cx + w, cy}, {cx + w, cy + t}, {cx + t, cy + t}, {cx + t, cy + h}, {cx, cy + h}};
      } else {
        int t2 = std::min(t, std::max(1, w / 3));
        p = {{cx, cy}, {cx + w, cy}, {cx + w, cy + h}, {cx + w - t2, cy + h}, {cx + w - t2, cy + t},
             {cx + t2, cy + t}, {cx + t2, cy + h}, {cx, cy + h}};
      }
      break;
    }
    case 4: { // degenerate
      switch (g.ri(6)) {
        case 0: p = {{cx, cy}}; break;
        case 1: p = {{cx, cy}, {cx + w, cy + h}}; break;
        case 2: p = {{cx, cy}, {cx + w, cy}, {cx + 2 * w, cy}}; break;              // horizontal line
        case 3: p = {{cx, cy}, {cx, cy + h}, {cx, cy + 2 * h}, {cx, cy + h}}; break; // vertical line
        case 4: p = {{cx, cy}, {cx, cy}, {cx + w, cy}, {cx + w, cy}, {cx + w, cy + h}}; break;
        default: p = {{cx, cy}, {cx + w, cy + h}, {cx + 2 * w, cy + 2 * h}}; break;  // diagonal line
      }
      break;
    }
    case 5: { // self-touching or self-crossing
      switch (g.ri(5)) {
        case 0: p = {{cx, cy}, {cx + w, cy + h}, {cx + w, cy}, {cx, cy + h}}; break; // bow tie
        case 1: p = {{cx, cy}, {cx + w, cy + h}, {cx + 2 * w, cy}, {cx + w, cy}, {cx + w, cy - h}, {cx + 2 * w, cy}, {cx, cy}}; break;
        case 2: p = {{cx, cy}, {cx + w, cy}, {cx + w, cy + h}, {cx + w, cy}, {cx + 2 * w, cy}, {cx + 2 * w, cy - h}}; break; // spike
        case 3: p = {{cx, cy}, {cx + w, cy}, {cx + w, cy + h}, {cx, cy + h}, {cx, cy}, {cx - w, cy}, {cx - w, cy - h}, {cx, cy - h}}; break; // figure eight
        default: p = {{cx, cy}, {cx + w, cy + h}, {cx - w, cy + h}, {cx + w, cy}, {cx - w, cy}}; break; // pentagram-like
      }
      break;
    }
    default: { // vertex soup
      int n = g.range(3, 10);
      for (int i = 0; i < n; ++i) {
        p.push_back({cx + g.range(-r, r), cy + g.range(-r, r)});
      }
      break;
    }
  }
  if (g.ri(2) == 0) {
    std::reverse(p.begin(), p.end());
  }
  if (p.size() > 1) {
    std::rotate(p.begin(), p.begin() + g.ri(static_cast<int>(p.size())), p.end());
  }
  return p;
}

// ---------------------------------------------------------------------------------------------
// Helpers on the upstream types.

ICOORDELT_LIST *make_list(const Pts &p) {
  auto *list = new ICOORDELT_LIST;
  ICOORDELT_IT it(list);
  for (const auto &v : p) {
    it.add_to_end(new ICOORDELT(static_cast<TDimension>(v.first), static_cast<TDimension>(v.second)));
  }
  return list;
}

POLY_BLOCK *make_block(const Pts &p, PolyBlockType type) {
  return new POLY_BLOCK(make_list(p), type);
}

// A copy of the vertices of a polygon, built the way render_mask copies them.
POLY_BLOCK *copy_block(POLY_BLOCK *src) {
  auto *list = new ICOORDELT_LIST;
  list->deep_copy(src->points(), ICOORDELT::deep_copy);
  return new POLY_BLOCK(list, src->isA());
}

void put_box(Line &l, const TBOX &b) {
  l.add(b.left());
  l.add(b.bottom());
  l.add(b.right());
  l.add(b.top());
}

void put_list(Line &l, ICOORDELT_LIST *list) {
  l.add(list->length());
  ICOORDELT_IT it(list);
  if (!list->empty()) {
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
      l.add(it.data()->x());
      l.add(it.data()->y());
    }
  }
}

void put_block(Line &l, POLY_BLOCK *b) {
  l.add(static_cast<int>(b->isA()));
  l.add(b->IsText());
  put_list(l, b->points());
  put_box(l, *b->bounding_box());
}

// Query points of a polygon: its vertices, the midpoints of its edges and a 13 x 13 grid over the
// bounding box widened by 2 on every side.
Pts query_points(POLY_BLOCK *b) {
  Pts q;
  ICOORDELT_IT it(b->points());
  do {
    ICOORD cur = *it.data();
    ICOORD nxt = *it.data_relative(1);
    q.push_back({cur.x(), cur.y()});
    q.push_back({(cur.x() + nxt.x()) / 2, (cur.y() + nxt.y()) / 2});
    it.forward();
  } while (!it.at_first());
  const TBOX &box = *b->bounding_box();
  int x0 = box.left() - 2;
  int y0 = box.bottom() - 2;
  int w = box.right() - box.left() + 4;
  int h = box.top() - box.bottom() + 4;
  for (int j = 0; j <= 12; ++j) {
    for (int i = 0; i <= 12; ++i) {
      q.push_back({x0 + i * w / 12, y0 + j * h / 12});
    }
  }
  return q;
}

void put_winding(Line &l, POLY_BLOCK *b) {
  Pts q = query_points(b);
  uint64_t h = 14695981039346656037ULL;
  int nonzero = 0;
  for (const auto &p : q) {
    int w = b->winding_number(ICOORD(static_cast<TDimension>(p.first), static_cast<TDimension>(p.second)));
    mix(h, w);
    if (w != 0) {
      ++nonzero;
    }
  }
  l.add(static_cast<long long>(q.size()));
  l.add(nonzero);
  l.text(hex64(h));
}

void put_scanlines(Line &l, POLY_BLOCK *b) {
  PB_LINE_IT it(b);
  const TBOX &box = *b->bounding_box();
  uint64_t h = 14695981039346656037ULL;
  int runs = 0;
  for (int y = box.bottom() - 1; y <= box.top() + 1; ++y) {
    ICOORDELT_LIST *segs = it.get_line(static_cast<TDimension>(y));
    mix(h, y);
    mix(h, segs->length());
    ICOORDELT_IT s(segs);
    if (!segs->empty()) {
      for (s.mark_cycle_pt(); !s.cycled_list(); s.forward()) {
        mix(h, s.data()->x());
        mix(h, s.data()->y());
        ++runs;
      }
    }
    delete segs;
  }
  l.add(runs);
  l.text(hex64(h));
}

void put_pdblk(Line &l, PDBLK &p) {
  put_box(l, p.bounding_box());
  put_list(l, &p.leftside);
  put_list(l, &p.rightside);
}

// A grid of contains() queries over the box widened by 2.
void put_pd_contains(Line &l, PDBLK &p) {
  TBOX box = p.bounding_box();
  int x0 = box.left() - 2;
  int y0 = box.bottom() - 2;
  int w = box.right() - box.left() + 4;
  int h = box.top() - box.bottom() + 4;
  uint64_t hash = 14695981039346656037ULL;
  int inside = 0;
  for (int j = 0; j <= 10; ++j) {
    for (int i = 0; i <= 10; ++i) {
      bool in = p.contains(ICOORD(static_cast<TDimension>(x0 + i * w / 10), static_cast<TDimension>(y0 + j * h / 10)));
      mix(hash, in);
      inside += in;
    }
  }
  l.add(inside);
  l.text(hex64(hash));
}

void put_rects(Line &l, PDBLK &p) {
  BLOCK_RECT_IT it(&p);
  uint64_t hash = 14695981039346656037ULL;
  int n = 0;
  for (it.start_block(); !it.cycled_rects(); it.forward()) {
    ICOORD bl, tr;
    it.bounding_box(bl, tr);
    mix(hash, bl.x());
    mix(hash, bl.y());
    mix(hash, tr.x());
    mix(hash, tr.y());
    ++n;
  }
  l.add(n);
  l.text(hex64(hash));
}

// get_line for every y of the block, ascending, descending and in a strided order, all with a
// fresh iterator, then the same ascending pass through one iterator switched between blocks.
void put_lines(Line &l, PDBLK &p, BLOCK_LINE_IT &reuse) {
  int lo = p.bounding_box().bottom();
  int hi = p.bounding_box().top();
  int count = hi - lo;
  uint64_t hash = 14695981039346656037ULL;
  {
    BLOCK_LINE_IT it(&p);
    for (int y = lo; y < hi; ++y) {
      TDimension xext = 0;
      TDimension start = it.get_line(static_cast<TDimension>(y), xext);
      mix(hash, start);
      mix(hash, xext);
    }
  }
  {
    BLOCK_LINE_IT it(&p);
    for (int y = hi - 1; y >= lo; --y) {
      TDimension xext = 0;
      TDimension start = it.get_line(static_cast<TDimension>(y), xext);
      mix(hash, start);
      mix(hash, xext);
    }
  }
  if (count > 0) {
    int step = (count % 7 != 0) ? 7 : ((count % 11 != 0) ? 11 : 13);
    BLOCK_LINE_IT it(&p);
    for (int k = 0; k < count; ++k) {
      int y = lo + static_cast<int>((static_cast<int64_t>(k) * step) % count);
      TDimension xext = 0;
      TDimension start = it.get_line(static_cast<TDimension>(y), xext);
      mix(hash, start);
      mix(hash, xext);
    }
    reuse.set_to_block(&p);
    for (int y = lo; y < hi; ++y) {
      TDimension xext = 0;
      TDimension start = reuse.get_line(static_cast<TDimension>(y), xext);
      mix(hash, start);
      mix(hash, xext);
    }
  }
  l.add(count);
  l.text(hex64(hash));
}

void put_mask(Line &l, PDBLK &p, FCOORD rr) {
  TBOX rb = p.bounding_box();
  rb.rotate(rr);
  int64_t area = static_cast<int64_t>(rb.width()) * rb.height();
  if (area > 300000) {
    l.tag("skip");
    return;
  }
  TBOX mask_box;
  Image img = p.render_mask(rr, &mask_box);
  put_box(l, mask_box);
  Pix *pix = img;
  if (pix == nullptr) {
    l.tag("null");
    return;
  }
  int w = pixGetWidth(pix);
  int h = pixGetHeight(pix);
  int wpl = pixGetWpl(pix);
  const uint32_t *data = pixGetData(pix);
  uint64_t hash = 14695981039346656037ULL;
  int64_t ones = 0;
  for (int y = 0; y < h; ++y) {
    for (int j = 0; j < wpl; ++j) {
      uint32_t v = data[y * wpl + j];
      if (j == wpl - 1 && (w & 31) != 0) {
        v &= ~0u << (32 - (w & 31));
      }
      mix(hash, v);
      ones += __builtin_popcount(v);
    }
  }
  l.add(w);
  l.add(h);
  l.add(ones);
  l.text(hex64(hash));
  pixDestroy(&pix);
}

// ---------------------------------------------------------------------------------------------

const float kRot90[4][2] = {{1.0f, 0.0f}, {0.0f, 1.0f}, {-1.0f, 0.0f}, {0.0f, -1.0f}};

FCOORD pick_rotation(Rng &g) {
  switch (g.ri(4)) {
    case 0: {
      int k = g.ri(4);
      return FCOORD(kRot90[k][0], kRot90[k][1]);
    }
    case 1: return FCOORD(0.6f, 0.8f);
    default: {
      int a = g.range(-20, 20);
      int b = g.range(-20, 20);
      if (a == 0 && b == 0) {
        a = 16;
      }
      return FCOORD(a / 16.0f, b / 16.0f);
    }
  }
}

// Staircase side list: strictly increasing y from ymin to ymax, random x inside [xmin, xmax].
Pts make_side(Rng &g, int xmin, int xmax, int ymin, int ymax) {
  Pts p;
  p.push_back({g.range(xmin, xmax), ymin});
  int h = ymax - ymin;
  if (h >= 2) {
    int steps = g.range(0, std::min(4, h - 1));
    std::vector<int> ys;
    for (int i = 0; i < steps; ++i) {
      ys.push_back(g.range(ymin + 1, ymax - 1));
    }
    std::sort(ys.begin(), ys.end());
    ys.erase(std::unique(ys.begin(), ys.end()), ys.end());
    for (int y : ys) {
      p.push_back({g.range(xmin, xmax), y});
    }
  }
  p.push_back({g.range(xmin, xmax), ymax});
  return p;
}

void put_pts(Line &l, const Pts &p) {
  l.add(static_cast<long long>(p.size()));
  for (const auto &v : p) {
    l.add(v.first);
    l.add(v.second);
  }
}

void run_scenario(int n, std::ostream &out) {
  Rng g{static_cast<uint64_t>(n + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();

  Line in;
  Line res;
  in.s << "S " << n;

  // Polygon A.
  int kindA = g.ri(7);
  int scale = g.ri(5);
  if (n % 5 == 0) {
    scale = g.ri(3);
  }
  int ctorA = 0; // set by the generator for a plain rectangle; unused, the vertex list is the input
  Pts ptsA = gen_polygon(g, kindA, scale, ctorA);
  PolyBlockType typeA = static_cast<PolyBlockType>(g.ri(PT_COUNT));
  // Polygon B: independent, a copy, shifted, shrunk, a box inside or a box around A.
  int modeB = g.ri(7);
  int ctorB = 0;
  Pts ptsB;
  PolyBlockType typeB = static_cast<PolyBlockType>(g.ri(PT_COUNT));
  TBOX boxB;
  POLY_BLOCK *tmpA = make_block(ptsA, typeA);
  TBOX bbA = *tmpA->bounding_box();
  switch (modeB) {
    case 0: {
      int kindB = g.ri(7);
      int scaleB = g.ri(5) % (scale + 1);
      ptsB = gen_polygon(g, kindB, scaleB, ctorB);
      break;
    }
    case 1: ptsB = ptsA; break;
    case 2: {
      int dx = g.range(-3, 3);
      int dy = g.range(-3, 3);
      ptsB = ptsA;
      for (auto &v : ptsB) {
        v.first += dx;
        v.second += dy;
      }
      break;
    }
    case 3: {
      int cx = (bbA.left() + bbA.right()) / 2;
      int cy = (bbA.bottom() + bbA.top()) / 2;
      ptsB = ptsA;
      for (auto &v : ptsB) {
        v.first = cx + (v.first - cx) / 2;
        v.second = cy + (v.second - cy) / 2;
      }
      break;
    }
    case 4: {
      int s = g.range(0, 3);
      boxB = TBOX(bbA.left() + s, bbA.bottom() + s, std::max<int>(bbA.left() + s, bbA.right() - s),
                  std::max<int>(bbA.bottom() + s, bbA.top() - s));
      ctorB = 2;
      break;
    }
    default: {
      int s = g.range(0, 3);
      boxB = TBOX(bbA.left() - s, bbA.bottom() - s, bbA.right() + s, bbA.top() + s);
      ctorB = 2;
      break;
    }
  }
  if (ctorB == 0 && modeB != 0 && ptsB.empty()) {
    ptsB = ptsA;
  }
  FCOORD rot = pick_rotation(g);
  FCOORD rot2 = pick_rotation(g);
  int shiftx = g.range(-40, 40);
  int shifty = g.range(-40, 40);

  // Input of the polygons.
  in.add(static_cast<int>(typeA));
  put_pts(in, ptsA);
  in.add(static_cast<int>(typeB));
  in.add(ctorB);
  if (ctorB == 2) {
    put_box(in, boxB);
  } else {
    put_pts(in, ptsB);
  }
  in.add(fbits(rot.x()));
  in.add(fbits(rot.y()));
  in.add(fbits(rot2.x()));
  in.add(fbits(rot2.y()));
  in.add(shiftx);
  in.add(shifty);

  POLY_BLOCK *A = tmpA;
  POLY_BLOCK *B = ctorB == 2 ? new POLY_BLOCK(boxB, typeB) : make_block(ptsB, typeB);

  // ---- POLY_BLOCK results.
  res.tag("A");
  put_block(res, A);
  res.tag("B");
  put_block(res, B);
  res.tag("WA");
  put_winding(res, A);
  res.tag("WB");
  put_winding(res, B);
  res.tag("WAB"); // winding numbers of A at the vertices of B and back
  {
    ICOORDELT_IT it(B->points());
    uint64_t h = 14695981039346656037ULL;
    do {
      mix(h, A->winding_number(*it.data()));
      it.forward();
    } while (!it.at_first());
    it.set_to_list(A->points());
    do {
      mix(h, B->winding_number(*it.data()));
      it.forward();
    } while (!it.at_first());
    res.text(hex64(h));
  }
  res.tag("C");
  res.add(A->contains(B));
  res.add(B->contains(A));
  res.add(A->overlap(B));
  res.add(B->overlap(A));
  res.add(A->contains(A));
  res.add(A->overlap(A));
  res.tag("LA");
  put_scanlines(res, A);
  res.tag("LB");
  put_scanlines(res, B);

  POLY_BLOCK *R1 = copy_block(A);
  R1->rotate(rot);
  res.tag("R1");
  put_block(res, R1);
  res.tag("LR1");
  put_scanlines(res, R1);
  POLY_BLOCK *R2 = copy_block(A);
  R2->reflect_in_y_axis();
  res.tag("R2");
  put_block(res, R2);
  res.tag("LR2");
  put_scanlines(res, R2);
  R2->reflect_in_y_axis();
  res.tag("R2b");
  put_block(res, R2);
  POLY_BLOCK *R3 = copy_block(A);
  R3->move(ICOORD(static_cast<TDimension>(shiftx), static_cast<TDimension>(shifty)));
  res.tag("R3");
  put_block(res, R3);
  POLY_BLOCK *R4 = copy_block(B);
  R4->rotate(rot2);
  R4->reflect_in_y_axis();
  R4->move(ICOORD(static_cast<TDimension>(shiftx), static_cast<TDimension>(shifty)));
  res.tag("R4");
  put_block(res, R4);
  res.tag("R4c");
  res.add(R1->contains(R4));
  res.add(R4->contains(R1));
  res.add(R1->overlap(R4));
  res.add(R4->overlap(R1));
  res.tag("WR4");
  put_winding(res, R4);

  // ---- PDBLK results.
  int padl = g.range(0, 6);
  int padb = g.range(0, 6);
  int padr = g.range(0, 6);
  int padt = g.range(0, 6);
  if (g.ri(3) == 0) {
    padl = padb = padr = padt = 0;
  }
  int xmin = bbA.left() - padl;
  int ymin = bbA.bottom() - padb;
  int xmax = bbA.right() + padr;
  int ymax = bbA.top() + padt;
  Pts leftPts = make_side(g, xmin, xmax, ymin, ymax);
  Pts rightPts = make_side(g, xmin, xmax, ymin, ymax);
  in.add(xmin);
  in.add(ymin);
  in.add(xmax);
  in.add(ymax);
  put_pts(in, leftPts);
  put_pts(in, rightPts);

  PDBLK pd1(static_cast<TDimension>(xmin), static_cast<TDimension>(ymin), static_cast<TDimension>(xmax), static_cast<TDimension>(ymax));
  res.tag("P1");
  put_pdblk(res, pd1);
  res.add(pd1.index());
  pd1.set_index(n);
  res.add(pd1.index());
  res.add(pd1.poly_block() == nullptr);
  put_pd_contains(res, pd1);
  put_rects(res, pd1);
  BLOCK_LINE_IT reuse(&pd1);
  res.tag("L1");
  put_lines(res, pd1, reuse);

  PDBLK pd2(static_cast<TDimension>(xmin), static_cast<TDimension>(ymin), static_cast<TDimension>(xmax), static_cast<TDimension>(ymax));
  pd2.set_sides(make_list(leftPts), make_list(rightPts));
  res.tag("P2");
  put_pdblk(res, pd2);
  put_pd_contains(res, pd2);
  put_rects(res, pd2);
  res.tag("L2");
  put_lines(res, pd2, reuse);
  {
    ICOORD bl, tr;
    pd2.bounding_box(bl, tr);
    res.add(bl.x());
    res.add(bl.y());
    res.add(tr.x());
    res.add(tr.y());
  }
  PDBLK pd3;
  pd3 = pd2;
  res.tag("P3");
  put_pdblk(res, pd3);
  res.add(pd3.index());
  res.add(pd3.poly_block() == nullptr);
  put_pd_contains(res, pd3);
  pd2.move(ICOORD(static_cast<TDimension>(shiftx), static_cast<TDimension>(shifty)));
  res.tag("P2m");
  put_pdblk(res, pd2);
  put_pd_contains(res, pd2);
  put_rects(res, pd2);
  res.tag("L2m");
  put_lines(res, pd2, reuse);
  pd1.move(ICOORD(static_cast<TDimension>(-shiftx), static_cast<TDimension>(shifty)));
  res.tag("P1m");
  put_pdblk(res, pd1);
  put_pd_contains(res, pd1);
  pd1.move(ICOORD(static_cast<TDimension>(shiftx), static_cast<TDimension>(-shifty)));

  // render_mask without and with a polygon.
  FCOORD rotations[4] = {FCOORD(1.0f, 0.0f), rot, FCOORD(0.0f, 1.0f), rot2};
  res.tag("M1");
  for (const FCOORD &r : rotations) {
    put_mask(res, pd1, r);
  }
  pd1.set_poly_block(copy_block(A));
  res.tag("PB");
  res.add(pd1.poly_block() != nullptr);
  res.add(static_cast<int>(pd1.poly_block()->isA()));
  put_box(res, *pd1.poly_block()->bounding_box());
  res.tag("M2");
  for (const FCOORD &r : rotations) {
    put_mask(res, pd1, r);
  }
  // The same polygon in a block with a box that is not the polygon box: shifted and padded.
  PDBLK pd4(static_cast<TDimension>(xmin + shiftx / 8), static_cast<TDimension>(ymin + shifty / 8),
            static_cast<TDimension>(xmax + padr), static_cast<TDimension>(ymax + padt));
  pd4.set_poly_block(copy_block(R1));
  res.tag("M3");
  for (const FCOORD &r : rotations) {
    put_mask(res, pd4, r);
  }
  pd4.set_poly_block(nullptr);

  out << in.s.str() << " |" << res.s.str() << '\n';
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    return 1;
  }
  std::ofstream out(argv[1]);
  int count = std::stoi(argv[2]);
  for (int i = 0; i < count; ++i) {
    run_scenario(i, out);
  }
  return 0;
}
