// Native reference for TBLOB, TESSLINE, EDGEPT, TWERD and DENORM: ccstruct/blobs.cpp (with the
// polygonal approximation of ApproximateOutline) and ccstruct/normalis.cpp, on top of the outlines of
// textord/scanedg.cpp (block_edges). Everything is the real upstream code.
//
// Usage: harness BINARIZE_DIR WERD_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   WERD_DIR      the output directory of the werd harness: its synthetic/*.pnm page images are used too.
//   OUT_DIR       receives blobs-expected.txt.
//
// For every image the harness runs block_edges over the whole image, builds the C_BLOBs, gives the
// outlines of some of them sub-pixel edge offsets from a synthetic grey image, and then runs
//   poly_plain, poly_detail   TBLOB::PolygonalCopy of every blob (allow_detailed_fx false and true);
//   tess_ops                  Rotate, Move, Scale, hidden points, ComputeBoundingBoxes, Contains,
//                             SegmentCrossesOutline, EDGEPT segment functions, copies;
//   edges                     ComputeMoments, GetPreciseBoundingBox, GetEdgeCoords of the blob as
//                             it is, normalized, and rotated for classification;
//   nonlinear                 DENORM::SetupNonLinear from the edge coords, transforms, copies;
//   blnorm                    TWERD::PolygonalCopy, BLNormalize with rows and blocks, MergeBlobs,
//                             copies, divisible_blob / divide_blobs, EliminateDuplicateOutlines,
//                             CorrectBlobOrder.
// After the images the standalone cases run: random polygons without source outlines, IsCrossed,
// random DENORM chains and maps, XHeightRange, and the cases of unittest/denorm_test.cc.
//
// Output: "I <key> <w> <h> <outlines>" starts an image, then sections. A section is
//   "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at
//   most 40 (or when the environment variable BLOBS_FULL is set), otherwise the first 12 and the last
//   4. The hash covers every line. The managed test (tests/Tesseract.Managed.Tests/CCStruct/
//   BlobsDifferentialTests.cs) repeats every operation and must write the identical lines; the
//   operations are mirrored there: keep both files in step.
#include "blobs.h"
#include "coutln.h"
#include "crakedge.h"
#include "edgloop.h"
#include "image.h"
#include "normalis.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pdblock.h"
#include "points.h"
#include "rect.h"
#include "scanedg.h"
#include "stepblob.h"
#include "unicharset.h"
#include "werd.h"

#include <allheaders.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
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
constexpr int kMaxNonLinearArea = 90000;

bool g_full = false;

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

// The x draw comes before the y draw: the order of evaluation of arguments is unspecified.
ICOORD rnd_vec(Rng &g, int lo, int hi) {
  int x = g.range(lo, hi);
  int y = g.range(lo, hi);
  return ICOORD(static_cast<TDimension>(x), static_cast<TDimension>(y));
}

void mix(uint64_t &h, int64_t v) {
  h ^= static_cast<uint64_t>(v);
  h *= UINT64_C(1099511628211);
}

uint32_t fbits(float f) {
  uint32_t v;
  std::memcpy(&v, &f, 4);
  return v;
}

void mixf(uint64_t &h, float f) {
  mix(h, fbits(f));
}

std::string hex64(uint64_t v) {
  char buf[24];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

std::string hex32(uint32_t v) {
  char buf[16];
  snprintf(buf, sizeof(buf), "%08x", v);
  return buf;
}

std::string N(long long v) {
  return std::to_string(v);
}

typedef std::vector<std::string> Lines;

uint64_t hash_lines(const Lines &lines) {
  uint64_t h = kBasis;
  for (const std::string &s : lines) {
    for (unsigned char c : s) {
      mix(h, c);
    }
    mix(h, 10);
  }
  return h;
}

// A section: header with the count and the hash, then the lines (all, or the first 12 and last 4).
void emit(std::ostream &out, const std::string &name, const Lines &lines) {
  out << "S " << name << ' ' << lines.size() << ' ' << hex64(hash_lines(lines)) << '\n';
  if (g_full || lines.size() <= 40) {
    for (const std::string &s : lines) {
      out << s << '\n';
    }
  } else {
    for (size_t i = 0; i < 12; ++i) {
      out << lines[i] << '\n';
    }
    for (size_t i = lines.size() - 4; i < lines.size(); ++i) {
      out << lines[i] << '\n';
    }
  }
}

std::string box_text(const TBOX &b) {
  return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
}

std::string fc_text(const FCOORD &f) {
  return hex32(fbits(f.x())) + "," + hex32(fbits(f.y()));
}

void mix_box(uint64_t &h, const TBOX &b) {
  mix(h, b.left());
  mix(h, b.bottom());
  mix(h, b.right());
  mix(h, b.top());
}

// ---- hashes of the structures ---------------------------------------------------------------------

uint64_t denorm_hash(const DENORM &d) {
  uint64_t h = kBasis;
  mix(h, d.inverse_ ? 1 : 0);
  mix(h, d.pix_ != nullptr ? 1 : 0);
  if (d.block_ != nullptr) {
    mix(h, 1);
    mixf(h, d.block_->re_rotation().x());
    mixf(h, d.block_->re_rotation().y());
    mixf(h, d.block_->classify_rotation().x());
    mixf(h, d.block_->classify_rotation().y());
  } else {
    mix(h, 0);
  }
  if (d.rotation_ != nullptr) {
    mix(h, 1);
    mixf(h, d.rotation_->x());
    mixf(h, d.rotation_->y());
  } else {
    mix(h, 0);
  }
  if (d.x_map_ != nullptr) {
    mix(h, 1 + static_cast<int64_t>(d.x_map_->size()));
    for (float f : *d.x_map_) {
      mixf(h, f);
    }
  } else {
    mix(h, 0);
  }
  if (d.y_map_ != nullptr) {
    mix(h, 1 + static_cast<int64_t>(d.y_map_->size()));
    for (float f : *d.y_map_) {
      mixf(h, f);
    }
  } else {
    mix(h, 0);
  }
  mixf(h, d.x_origin_);
  mixf(h, d.y_origin_);
  mixf(h, d.x_scale_);
  mixf(h, d.y_scale_);
  mixf(h, d.final_xshift_);
  mixf(h, d.final_yshift_);
  if (d.predecessor_ != nullptr) {
    mix(h, 1);
    mix(h, static_cast<int64_t>(denorm_hash(*d.predecessor_)));
  } else {
    mix(h, 0);
  }
  return h;
}

void mix_edgept(uint64_t &h, const EDGEPT *pt) {
  mix(h, pt->pos.x);
  mix(h, pt->pos.y);
  mix(h, pt->vec.x);
  mix(h, pt->vec.y);
  mix(h, pt->is_hidden ? 1 : 0);
  mix(h, pt->runlength);
  mix(h, pt->dir);
  mix(h, pt->fixed ? 1 : 0);
  mix(h, pt->start_step);
  mix(h, pt->step_count);
  if (pt->src_outline != nullptr) {
    mix(h, 1);
    mix(h, pt->src_outline->start_pos().x());
    mix(h, pt->src_outline->start_pos().y());
    mix(h, pt->src_outline->pathlength());
  } else {
    mix(h, 0);
  }
}

uint64_t tessline_hash(const TESSLINE *o) {
  uint64_t h = kBasis;
  mix(h, o->topleft.x);
  mix(h, o->topleft.y);
  mix(h, o->botright.x);
  mix(h, o->botright.y);
  mix(h, o->start.x);
  mix(h, o->start.y);
  mix(h, o->is_hole ? 1 : 0);
  int count = 0;
  if (o->loop != nullptr) {
    const EDGEPT *pt = o->loop;
    do {
      mix_edgept(h, pt);
      ++count;
      pt = pt->next;
    } while (pt != o->loop);
  }
  mix(h, count);
  return h;
}

uint64_t tblob_hash(const TBLOB *b) {
  uint64_t h = kBasis;
  int n = 0;
  for (const TESSLINE *o = b->outlines; o != nullptr; o = o->next) {
    mix(h, static_cast<int64_t>(tessline_hash(o)));
    ++n;
  }
  mix(h, n);
  return h;
}

uint64_t tblob_full_hash(const TBLOB *b) {
  uint64_t h = tblob_hash(b);
  mix(h, static_cast<int64_t>(denorm_hash(b->denorm())));
  return h;
}

uint64_t twerd_hash(const TWERD *w) {
  uint64_t h = kBasis;
  mix(h, w->latin_script ? 1 : 0);
  mix(h, static_cast<int64_t>(w->blobs.size()));
  for (const TBLOB *b : w->blobs) {
    mix(h, static_cast<int64_t>(tblob_full_hash(b)));
  }
  return h;
}

// The nested vectors of edge coordinates.
uint64_t coords_hash(const std::vector<std::vector<int>> &c) {
  uint64_t h = kBasis;
  mix(h, static_cast<int64_t>(c.size()));
  for (const auto &v : c) {
    mix(h, static_cast<int64_t>(v.size()));
    for (int x : v) {
      mix(h, x);
    }
  }
  return h;
}

// Transforms of 6 probe points through every transform function of the DENORM: the draws are the
// same on both sides.
uint64_t probe_hash(const DENORM &d, const TBOX &box, Rng &g) {
  uint64_t h = kBasis;
  const DENORM *root = d.RootDenorm();
  for (int i = 0; i < 6; ++i) {
    int ix = g.range(box.left() - 10, box.right() + 10);
    int iy = g.range(box.bottom() - 10, box.top() + 10);
    int dx = g.ri(8);
    int dy = g.ri(8);
    TPOINT t(static_cast<TDimension>(ix), static_cast<TDimension>(iy));
    FCOORD f(ix + dx * 0.125f, iy + dy * 0.125f);
    TPOINT r;
    FCOORD fr;
    d.LocalNormTransform(t, &r);
    mix(h, r.x);
    mix(h, r.y);
    d.LocalNormTransform(f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.NormTransform(nullptr, t, &r);
    mix(h, r.x);
    mix(h, r.y);
    d.NormTransform(nullptr, f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.NormTransform(root, f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.LocalDenormTransform(t, &r);
    mix(h, r.x);
    mix(h, r.y);
    d.LocalDenormTransform(f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.DenormTransform(nullptr, t, &r);
    mix(h, r.x);
    mix(h, r.y);
    d.DenormTransform(nullptr, f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.DenormTransform(&d, f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
    d.DenormTransform(root, f, &fr);
    mixf(h, fr.x());
    mixf(h, fr.y());
  }
  return h;
}

// ---- helpers ---------------------------------------------------------------------------------------

void copy_outlines(C_OUTLINE_LIST *src, C_OUTLINE_LIST *dest) {
  C_OUTLINE_IT from(src);
  C_OUTLINE_IT to(dest);
  for (from.mark_cycle_pt(); !from.cycled_list(); from.forward()) {
    to.add_to_end(C_OUTLINE::deep_copy(from.data()));
  }
}

const FCOORD kRotations[5] = {FCOORD(0.0f, 1.0f), FCOORD(-1.0f, 0.0f), FCOORD(0.0f, -1.0f),
                              FCOORD(1.0f, 0.0f), FCOORD(0.8f, 0.6f)};
const float kScales[5] = {0.5f, 0.75f, 1.25f, 2.0f, 0.3333333f};
const float kShifts[4] = {0.0f, -3.5f, 2.0f, 10.25f};

// Three blocks: no rotation, a re-rotation with a classification rotation of +90 degrees, and one
// with -90 degrees.
struct Blocks {
  BLOCK *b[3];
  Blocks() {
    for (int i = 0; i < 3; ++i) {
      b[i] = new BLOCK("blk", true, 0, 0, 0, 0, 100, 100);
    }
    b[1]->set_re_rotation(FCOORD(0.8f, -0.6f));
    b[1]->set_classify_rotation(FCOORD(0.0f, 1.0f));
    b[2]->set_re_rotation(FCOORD(0.0f, 1.0f));
    b[2]->set_classify_rotation(FCOORD(0.0f, -1.0f));
  }
};

// A row with one spline segment under the box.
ROW *make_row(const TBOX &box, Rng &g) {
  int32_t xstarts[2] = {box.left() - 20, box.right() + 20};
  int ia = g.ri(5);
  int ib = g.range(-3, 3);
  int ic = g.ri(5);
  double coeffs[3] = {(ia - 2) * 2e-5, ib / 16.0, static_cast<double>(box.bottom() + ic)};
  int xh = g.range(8, 60);
  float x_height = xh / 2.0f;
  return new ROW(1, xstarts, coeffs, x_height, 5.0f, -3.0f, 1, 10);
}

// ---- the scenario of one image ---------------------------------------------------------------------

// Edges, moments and the precise box of a blob in the state it is in.
std::string edge_line(const TBLOB *t) {
  TBOX box = t->bounding_box();
  FCOORD center;
  FCOORD second;
  int len = t->ComputeMoments(&center, &second);
  TBOX precise;
  t->GetPreciseBoundingBox(&precise);
  std::vector<std::vector<int>> xc;
  std::vector<std::vector<int>> yc;
  t->GetEdgeCoords(box, xc, yc);
  return box_text(box) + " " + N(len) + " " + fc_text(center) + " " + fc_text(second) + " " +
         box_text(precise) + " " + hex64(coords_hash(xc)) + " " + hex64(coords_hash(yc));
}

void run_image(std::ostream &out, const std::string &key, Pix *bin, uint64_t seed) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  PDBLK blk(0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  C_OUTLINE_LIST base;
  C_OUTLINE_IT it(&base);
  Image img(bin);
  block_edges(img, &blk, &it);
  int n = base.length();
  out << "I " << key << ' ' << w << ' ' << h << ' ' << n << '\n';
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0xABCDEF)};
  g.next();
  g.next();

  C_BLOB_LIST good;
  {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB_LIST bad;
    C_BLOB_IT gi(&good);
    C_BLOB_IT bi(&bad);
    C_BLOB::ConstructBlobsFromOutlines(true, &ol, &gi, &bi);
  }
  std::vector<C_BLOB *> blobs;
  {
    C_BLOB_IT bit(&good);
    for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward()) {
      blobs.push_back(bit.data());
    }
  }
  int nb = static_cast<int>(blobs.size());

  // A grey image: edge offsets with sub-pixel positions for about a third of the blobs.
  {
    Pix *grey = pixCreate(w, h, 8);
    Rng gn{seed * UINT64_C(0x2545F4914F6CDD1D) + UINT64_C(77)};
    for (int y = 0; y < h; ++y) {
      for (int x = 0; x < w; ++x) {
        l_uint32 bit = 0;
        pixGetPixel(bin, x, y, &bit);
        int noise = static_cast<int>(gn.next() % 41) - 20;
        pixSetPixel(grey, x, y, (bit != 0 ? 30 : 220) + noise);
      }
    }
    Image grey_image(grey);
    for (C_BLOB *b : blobs) {
      if (g.ri(3) == 0) {
        b->ComputeEdgeOffsets(128, grey_image);
      }
    }
    pixDestroy(&grey);
  }

  // PolygonalCopy of every blob.
  for (int detail = 0; detail < 2; ++detail) {
    Lines lines;
    for (int i = 0; i < nb; ++i) {
      TBLOB *t = TBLOB::PolygonalCopy(detail != 0, blobs[i]);
      lines.push_back(N(i) + " " + N(t->NumOutlines()) + " " + box_text(t->bounding_box()) + " " +
                      N(t->BBArea()) + " " + hex64(tblob_full_hash(t)));
      delete t;
    }
    emit(out, detail != 0 ? "poly_detail" : "poly_plain", lines);
  }

  // The sample of blobs for the heavier operations.
  std::vector<int> sample;
  {
    int stride = std::max(1, nb / 60);
    for (int i = 0; i < nb; i += stride) {
      sample.push_back(i);
    }
  }

  Blocks blocks;

  // Operations on single blobs.
  {
    Lines lines;
    int k = 0;
    for (int s : sample) {
      TBLOB *t = TBLOB::PolygonalCopy(k % 2 == 0, blobs[s]);
      for (int step = 0; step < 6; ++step) {
        int op = g.ri(8);
        uint64_t extra = kBasis;
        if (op == 0) {
          FCOORD rot = kRotations[g.ri(5)];
          t->Rotate(rot);
        } else if (op == 1) {
          ICOORD vec = rnd_vec(g, -40, 40);
          t->Move(vec);
        } else if (op == 2) {
          float factor = kScales[g.ri(5)];
          t->Scale(factor);
        } else if (op == 3) {
          for (TESSLINE *o = t->outlines; o != nullptr; o = o->next) {
            EDGEPT *pt = o->loop;
            do {
              if (g.ri(4) == 0) {
                pt->Hide();
              }
              pt = pt->next;
            } while (pt != o->loop);
          }
          t->ComputeBoundingBoxes();
        } else if (op == 4) {
          for (TESSLINE *o = t->outlines; o != nullptr; o = o->next) {
            EDGEPT *pt = o->loop;
            do {
              pt->Reveal();
              pt = pt->next;
            } while (pt != o->loop);
          }
          t->ComputeBoundingBoxes();
        } else if (op == 5) {
          TBOX box = t->bounding_box();
          for (int i = 0; i < 8; ++i) {
            int x1 = g.range(box.left() - 3, box.right() + 3);
            int y1 = g.range(box.bottom() - 3, box.top() + 3);
            int x2 = g.range(box.left() - 3, box.right() + 3);
            int y2 = g.range(box.bottom() - 3, box.top() + 3);
            TPOINT p1(static_cast<TDimension>(x1), static_cast<TDimension>(y1));
            TPOINT p2(static_cast<TDimension>(x2), static_cast<TDimension>(y2));
            mix(extra, t->Contains(p1) ? 1 : 0);
            mix(extra, t->SegmentCrossesOutline(p1, p2) ? 1 : 0);
            mix(extra, TPOINT::IsCrossed(p1, p2, TPOINT(0, 0), TPOINT(static_cast<TDimension>(x1), static_cast<TDimension>(y2))) ? 1 : 0);
          }
          for (TESSLINE *o = t->outlines; o != nullptr; o = o->next) {
            int mn;
            int mx;
            int vx = g.range(0, 3);
            int vy = g.range(1, 5);
            TPOINT vertical(static_cast<TDimension>(vx), static_cast<TDimension>(vy));
            o->MinMaxCrossProduct(vertical, &mn, &mx);
            mix(extra, mn);
            mix(extra, mx);
            mix(extra, o->BBArea());
            mix(extra, o->SameBox(*o) ? 1 : 0);
            mix(extra, o->SameOutlineCycle(*o) ? 1 : 0);
          }
        } else if (op == 6) {
          for (TESSLINE *o = t->outlines; o != nullptr; o = o->next) {
            EDGEPT *pt = o->loop;
            int steps = g.ri(5);
            EDGEPT *end = pt;
            for (int i = 0; i < steps; ++i) {
              end = end->next;
            }
            TBOX sb = pt->SegmentBox(end);
            mix_box(extra, sb);
            mix(extra, pt->SegmentArea(end));
            int minp = g.range(1, 6);
            mix(extra, pt->ShortNonCircularSegment(minp, end) ? 1 : 0);
            int xf = g.range(1, 4);
            mix(extra, pt->WeightedDistance(*end, xf));
            mix(extra, pt->EqualPos(*end) ? 1 : 0);
            EDGEPT copy(*pt);
            mix_edgept(extra, &copy);
            mix(extra, copy.next == nullptr && copy.prev == nullptr ? 1 : 0);
            EDGEPT *best = o->FindBestStartPt();
            int index = 0;
            for (EDGEPT *p = o->loop; p != best; p = p->next) {
              ++index;
            }
            mix(extra, index);
            pt->MarkChop();
            mix(extra, pt->IsChopPt() ? 1 : 0);
            pt->dir = 0;
          }
        } else {
          TBLOB copy(*t);
          mix(extra, static_cast<int64_t>(tblob_full_hash(&copy)));
          mix(extra, copy.NumOutlines());
          TBLOB *shallow = TBLOB::ShallowCopy(*t);
          mix(extra, static_cast<int64_t>(tblob_full_hash(shallow)));
          delete shallow;
          TBLOB assigned;
          assigned = *t;
          mix(extra, static_cast<int64_t>(tblob_full_hash(&assigned)));
        }
        lines.push_back(N(k) + " " + N(op) + " " + hex64(tblob_full_hash(t)) + " " + hex64(extra));
      }
      delete t;
      ++k;
    }
    emit(out, "tess_ops", lines);
  }

  // Edge features: moments, precise box and edge coords, as the blob is, normalized, and rotated
  // for classification.
  {
    Lines lines;
    int k = 0;
    for (int s : sample) {
      for (int detail = 0; detail < 2; ++detail) {
        TBLOB *t = TBLOB::PolygonalCopy(detail != 0, blobs[s]);
        std::string line = N(k) + " " + N(detail) + " a " + edge_line(t);
        lines.push_back(line);
        int bi = g.range(0, 2);
        BLOCK *block = blocks.b[bi];
        TBOX box = t->bounding_box();
        int xh = g.range(10, 50);
        int inv = g.ri(2);
        float scale = static_cast<float>(kBlnXHeight) / xh;
        t->Normalize(block, nullptr, nullptr, static_cast<float>(box.x_middle()),
                     static_cast<float>(box.bottom()), scale, scale, 0.0f,
                     static_cast<float>(kBlnBaselineOffset), inv != 0, nullptr);
        lines.push_back(N(k) + " " + N(detail) + " b " + N(bi) + " " + hex64(tblob_full_hash(t)) + " " +
                        edge_line(t));
        TBLOB *rotated = t->ClassifyNormalizeIfNeeded();
        if (rotated != nullptr) {
          lines.push_back(N(k) + " " + N(detail) + " c " + hex64(tblob_full_hash(rotated)) + " " +
                          edge_line(rotated));
          lines.push_back(N(k) + " " + N(detail) + " d " +
                          hex64(probe_hash(rotated->denorm(), rotated->bounding_box(), g)));
          delete rotated;
        } else {
          lines.push_back(N(k) + " " + N(detail) + " c none");
        }
        delete t;
      }
      ++k;
    }
    emit(out, "edges", lines);
  }

  // Non-linear normalization from the edge coordinates.
  {
    Lines lines;
    int k = 0;
    for (int s : sample) {
      TBLOB *t = TBLOB::PolygonalCopy(true, blobs[s]);
      t->Normalize(nullptr, nullptr, nullptr, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f, 0.0f, false, nullptr);
      TBOX box = t->bounding_box();
      if (static_cast<int64_t>(box.width()) * box.height() <= kMaxNonLinearArea) {
        std::vector<std::vector<int>> xc;
        std::vector<std::vector<int>> yc;
        t->GetEdgeCoords(box, xc, yc);
        DENORM d;
        const DENORM *pred = (k % 2 == 0) ? nullptr : &t->denorm();
        int tw = g.range(20, 200);
        int th = g.range(20, 200);
        int fx = g.range(-20, 20);
        int fy = g.range(-20, 20);
        d.SetupNonLinear(pred, box, static_cast<float>(tw), static_cast<float>(th),
                         static_cast<float>(fx), static_cast<float>(fy), xc, yc);
        DENORM copy(d);
        DENORM assigned;
        assigned = d;
        // The probes draw random numbers: one statement each, in this order.
        uint64_t hd = denorm_hash(d);
        uint64_t pd = probe_hash(d, box, g);
        uint64_t hc = denorm_hash(copy);
        uint64_t pc = probe_hash(copy, box, g);
        lines.push_back(N(k) + " " + box_text(box) + " " + hex64(hd) + " " + hex64(pd) + " " + hex64(hc) +
                        " " + hex64(pc) + " " + hex64(denorm_hash(assigned)));
      } else {
        lines.push_back(N(k) + " big");
      }
      delete t;
      ++k;
    }
    emit(out, "nonlinear", lines);
  }

  // Words: TWERD::PolygonalCopy, BLNormalize, MergeBlobs, copies and outline operations.
  {
    Lines lines;
    int pos = 0;
    int word_index = 0;
    while (pos < nb && word_index < 120) {
      int size = g.range(1, 6);
      size = std::min(size, nb - pos);
      C_BLOB_LIST group;
      C_BLOB_IT git(&group);
      for (int i = 0; i < size; ++i) {
        git.add_to_end(C_BLOB::deep_copy(blobs[pos + i]));
      }
      pos += size;
      int blanks = g.range(0, 3);
      WERD word(&group, static_cast<uint8_t>(blanks), "w");
      bool latin = g.ri(2) == 0;
      word.set_flag(W_SCRIPT_IS_LATIN, latin);
      int detail = g.ri(2);
      TWERD *tw = TWERD::PolygonalCopy(detail != 0, &word);
      TBOX wbox = tw->bounding_box();
      lines.push_back("w" + N(word_index) + " " + N(tw->NumBlobs()) + " " + N(tw->latin_script ? 1 : 0) + " " +
                      box_text(wbox) + " " + hex64(twerd_hash(tw)));

      // BLNormalize variants.
      for (int v = 0; v < 4; ++v) {
        TWERD *t2 = new TWERD(*tw);
        ROW *row = make_row(wbox, g);
        bool use_row = v % 2 == 0;
        int bi = g.range(0, 3);
        BLOCK *block = bi == 3 ? nullptr : blocks.b[bi];
        int inv = g.ri(2);
        int xh = g.range(8, 60);
        float x_height = xh / 2.0f;
        float shift = kShifts[g.ri(4)];
        bool numeric = g.ri(3) == 0;
        bool use_box = g.ri(3) == 0;
        int grow = g.range(0, 10);
        bool use_wd = g.ri(2) == 0;
        TBOX nbox = wbox;
        nbox.pad(grow, grow / 2);
        DENORM wd;
        t2->BLNormalize(block, use_row ? row : nullptr, nullptr, inv != 0, x_height, shift, numeric,
                        use_box ? &nbox : nullptr, use_wd ? &wd : nullptr);
        uint64_t ph = kBasis;
        for (TBLOB *b : t2->blobs) {
          mix(ph, static_cast<int64_t>(probe_hash(b->denorm(), b->bounding_box(), g)));
        }
        std::string wd_text = use_wd ? hex64(denorm_hash(wd)) + " " + hex64(probe_hash(wd, wbox, g)) : "nowd";
        lines.push_back("bln " + N(word_index) + " " + N(v) + " " + hex64(twerd_hash(t2)) + " " +
                        hex64(ph) + " " + wd_text);
        delete t2;
        delete row;
      }

      // MergeBlobs, ComputeBoundingBoxes, copies.
      {
        TWERD *t3 = new TWERD(*tw);
        int nblobs = static_cast<int>(t3->NumBlobs());
        int start = g.ri(nblobs + 1);
        int end = g.ri(nblobs + 3);
        t3->MergeBlobs(start, end);
        t3->ComputeBoundingBoxes();
        TWERD assigned;
        assigned = *t3;
        lines.push_back("merge " + N(word_index) + " " + N(start) + " " + N(end) + " " + N(t3->NumBlobs()) +
                        " " + box_text(t3->bounding_box()) + " " + hex64(twerd_hash(t3)) + " " +
                        hex64(twerd_hash(&assigned)));
        delete t3;
      }

      // divisible_blob, divide_blobs, EliminateDuplicateOutlines.
      if (tw->NumBlobs() >= 2) {
        for (int italic = 0; italic < 2; ++italic) {
          TWERD *t4 = new TWERD(*tw);
          t4->MergeBlobs(0, t4->NumBlobs());
          TBLOB *merged = t4->blobs[0];
          TPOINT loc(7, 9);
          bool divisible = divisible_blob(merged, italic != 0, &loc);
          std::string text = N(divisible ? 1 : 0) + " " + N(loc.x) + "," + N(loc.y);
          if (divisible) {
            TBLOB *other = new TBLOB;
            divide_blobs(merged, other, italic != 0, loc);
            text += " " + hex64(tblob_hash(merged)) + " " + hex64(tblob_hash(other)) + " " +
                    N(merged->NumOutlines()) + " " + N(other->NumOutlines());
            delete other;
          }
          lines.push_back("divide " + N(word_index) + " " + N(italic) + " " + text);
          delete t4;
        }
        {
          TWERD *t5 = new TWERD(*tw);
          t5->MergeBlobs(0, t5->NumBlobs());
          TBLOB *merged = t5->blobs[0];
          // Duplicates that walk the same cycle, rooted at another point of it.
          TESSLINE *o = merged->outlines;
          while (o != nullptr) {
            TESSLINE *following = o->next;
            if (g.ri(2) == 0) {
              TESSLINE *dup = new TESSLINE;
              dup->topleft = o->topleft;
              dup->botright = o->botright;
              dup->is_hole = true;
              dup->loop = o->loop->next;
              dup->next = following;
              o->next = dup;
            }
            o = following;
          }
          int before = merged->NumOutlines();
          merged->EliminateDuplicateOutlines();
          lines.push_back("dups " + N(word_index) + " " + N(before) + " " + N(merged->NumOutlines()) + " " +
                          hex64(tblob_hash(merged)));
          // Not eliminated: the loops are the shared ones, so the blob destructor must not free them
          // twice. The harness leaks instead.
          t5->blobs.clear();
          delete t5;
        }
        {
          TWERD *t6 = new TWERD(*tw);
          std::reverse(t6->blobs.begin(), t6->blobs.end());
          for (size_t i = 0; i + 1 < t6->blobs.size(); ++i) {
            t6->blobs[i]->CorrectBlobOrder(t6->blobs[i + 1]);
          }
          lines.push_back("order " + N(word_index) + " " + hex64(twerd_hash(t6)));
          delete t6;
        }
      }
      delete tw;
      ++word_index;
    }
    emit(out, "words", lines);
  }
  out << "ENDIMAGE\n";
}

// ---- standalone cases -------------------------------------------------------------------------------

// A random polygon as a circular list of EDGEPTs.
EDGEPT *random_cycle(Rng &g, int cx, int cy, int radius) {
  int count = g.range(3, 12);
  std::vector<EDGEPT *> pts;
  for (int i = 0; i < count; ++i) {
    EDGEPT *pt = new EDGEPT;
    int dx = g.range(-radius, radius);
    int dy = g.range(-radius, radius);
    pt->pos.x = static_cast<TDimension>(cx + dx);
    pt->pos.y = static_cast<TDimension>(cy + dy);
    pts.push_back(pt);
  }
  for (int i = 0; i < count; ++i) {
    pts[i]->next = pts[(i + 1) % count];
    pts[i]->prev = pts[(i + count - 1) % count];
  }
  return pts[0];
}

void run_polygons(std::ostream &out) {
  out << "POLYGONS\n";
  Rng g{UINT64_C(0xC0FFEE)};
  Blocks blocks;
  Lines lines;
  for (int i = 0; i < 240; ++i) {
    TBLOB *t = new TBLOB;
    int outlines = g.range(1, 3);
    int radius = g.range(4, 60);
    TESSLINE **tail = &t->outlines;
    for (int o = 0; o < outlines; ++o) {
      int cx = g.range(-40, 40);
      int cy = g.range(-40, 40);
      EDGEPT *cycle = random_cycle(g, cx, cy, radius);
      TESSLINE *line = TESSLINE::BuildFromOutlineList(cycle);
      line->is_hole = g.ri(4) == 0;
      *tail = line;
      tail = &line->next;
    }
    std::string text = N(i) + " " + hex64(tblob_full_hash(t)) + " " + edge_line(t);
    // Normalized in several ways, then edges again.
    int bi = g.range(0, 2);
    TBOX box = t->bounding_box();
    int xh = g.range(10, 50);
    float scale = static_cast<float>(kBlnXHeight) / xh;
    FCOORD rot = kRotations[g.ri(5)];
    bool use_rot = g.ri(2) == 0;
    t->Normalize(blocks.b[bi], use_rot ? &rot : nullptr, nullptr, static_cast<float>(box.x_middle()),
                 static_cast<float>(box.y_middle()), scale, scale, 0.0f,
                 static_cast<float>(kBlnBaselineOffset), g.ri(2) == 0, nullptr);
    text += " | " + hex64(tblob_full_hash(t)) + " " + edge_line(t);
    TBLOB *rotated = t->ClassifyNormalizeIfNeeded();
    if (rotated != nullptr) {
      text += " | " + hex64(tblob_full_hash(rotated)) + " " + edge_line(rotated);
      text += " " + hex64(probe_hash(rotated->denorm(), rotated->bounding_box(), g));
      delete rotated;
    }
    // Hidden points change the boxes.
    for (TESSLINE *o = t->outlines; o != nullptr; o = o->next) {
      EDGEPT *pt = o->loop;
      do {
        if (g.ri(3) == 0) {
          pt->Hide();
        }
        pt = pt->next;
      } while (pt != o->loop);
    }
    t->ComputeBoundingBoxes();
    text += " | " + hex64(tblob_hash(t)) + " " + edge_line(t);
    // Divisible and duplicate outlines.
    TPOINT loc(1, 2);
    bool divisible = divisible_blob(t, g.ri(2) == 0, &loc);
    text += " | " + N(divisible ? 1 : 0) + " " + N(loc.x) + "," + N(loc.y);
    lines.push_back(text);
    delete t;
  }
  emit(out, "polygons", lines);
}

void run_crossed(std::ostream &out) {
  out << "CROSSED\n";
  Rng g{UINT64_C(0xBADF00D)};
  Lines lines;
  uint64_t h = kBasis;
  int crossed = 0;
  for (int i = 0; i < 4000; ++i) {
    int range = (i % 2 == 0) ? 6 : 200;
    TDimension c[8];
    for (int k = 0; k < 8; ++k) {
      c[k] = static_cast<TDimension>(g.range(-range, range));
    }
    bool r = TPOINT::IsCrossed(TPOINT(c[0], c[1]), TPOINT(c[2], c[3]), TPOINT(c[4], c[5]),
                               TPOINT(c[6], c[7]));
    mix(h, r ? 1 : 0);
    crossed += r ? 1 : 0;
    if (i % 400 == 399) {
      lines.push_back(N(i) + " " + N(crossed) + " " + hex64(h));
    }
  }
  emit(out, "crossed", lines);
}

// The three cases of unittest/denorm_test.cc, with the transform results.
void run_denorm_cases(std::ostream &out) {
  out << "DENORM_CASES\n";
  Lines lines;
  auto check = [&](const std::string &name, const DENORM &denorm, TPOINT src, bool local) {
    TPOINT normed;
    if (local) {
      denorm.LocalNormTransform(src, &normed);
    } else {
      denorm.NormTransform(nullptr, src, &normed);
    }
    TPOINT denormed;
    if (local) {
      denorm.LocalDenormTransform(normed, &denormed);
    } else {
      denorm.DenormTransform(nullptr, normed, &denormed);
    }
    lines.push_back(name + " " + N(src.x) + "," + N(src.y) + " " + N(normed.x) + "," + N(normed.y) + " " +
                    N(denormed.x) + "," + N(denormed.y));
  };
  {
    DENORM denorm;
    denorm.SetupNormalization(nullptr, nullptr, nullptr, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                              static_cast<float>(kBlnBaselineOffset));
    check("none1l", denorm, TPOINT(1100, 2000), true);
    check("none1g", denorm, TPOINT(1100, 2000), false);
    check("none2l", denorm, TPOINT(900, 2100), true);
    check("none2g", denorm, TPOINT(900, 2100), false);
  }
  {
    DENORM denorm;
    FCOORD rotation90(0.0f, 1.0f);
    denorm.SetupNormalization(nullptr, &rotation90, nullptr, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                              static_cast<float>(kBlnBaselineOffset));
    check("rot1l", denorm, TPOINT(1100, 2000), true);
    check("rot1g", denorm, TPOINT(1100, 2000), false);
    check("rot2l", denorm, TPOINT(900, 2100), true);
    check("rot2g", denorm, TPOINT(900, 2100), false);
  }
  {
    DENORM denorm;
    denorm.SetupNormalization(nullptr, nullptr, nullptr, 1000.0f, 2000.0f, 2.0f, 3.0f, 0.0f,
                              static_cast<float>(kBlnBaselineOffset));
    DENORM denorm2;
    FCOORD rotation90(0.0f, 1.0f);
    denorm2.SetupNormalization(nullptr, &rotation90, &denorm, 128.0f, 128.0f, 0.5f, 0.25f, 0.0f, 0.0f);
    check("mul1l", denorm, TPOINT(1050, 2000), true);
    check("mul1g", denorm, TPOINT(1050, 2000), false);
    check("mul2l", denorm2, TPOINT(100, kBlnBaselineOffset), true);
    check("mul2g", denorm2, TPOINT(1050, 2000), false);
  }
  emit(out, "denorm_cases", lines);
}

// Random DENORM chains and non-linear maps.
void run_denorm_random(std::ostream &out) {
  out << "DENORM_RANDOM\n";
  Rng g{UINT64_C(0xD3A0B1)};
  Blocks blocks;
  Lines lines;
  for (int i = 0; i < 300; ++i) {
    DENORM chain[3];
    int depth = g.range(1, 3);
    FCOORD rots[3];
    for (int d = 0; d < depth; ++d) {
      int use_rot = g.ri(2);
      rots[d] = kRotations[g.ri(5)];
      int ox = g.range(-300, 300);
      int oy = g.range(-300, 300);
      int sx = g.range(1, 40);
      int sy = g.range(1, 40);
      int fx = g.range(-100, 100);
      int fy = g.range(-100, 100);
      int bi = g.range(0, 3);
      BLOCK *block = (d == 0 && bi < 3) ? blocks.b[bi] : nullptr;
      chain[d].SetupNormalization(block, use_rot != 0 ? &rots[d] : nullptr, d == 0 ? nullptr : &chain[d - 1],
                                  ox + 0.25f, oy - 0.5f, sx / 8.0f, sy / 8.0f, static_cast<float>(fx),
                                  static_cast<float>(fy));
    }
    TBOX box(-50, -50, 150, 120);
    std::string text = N(i) + " " + N(depth);
    for (int d = 0; d < depth; ++d) {
      text += " " + hex64(denorm_hash(chain[d])) + " " + hex64(probe_hash(chain[d], box, g));
    }
    // A non-linear map with random sorted coordinates.
    int width = g.range(1, 30);
    int height = g.range(1, 30);
    std::vector<std::vector<int>> xc(height);
    std::vector<std::vector<int>> yc(width);
    for (int y = 0; y < height; ++y) {
      int cnt = g.ri(5);
      for (int c = 0; c < cnt; ++c) {
        xc[y].push_back(g.range(-2, width + 2));
      }
      std::sort(xc[y].begin(), xc[y].end());
    }
    for (int x = 0; x < width; ++x) {
      int cnt = g.ri(5);
      for (int c = 0; c < cnt; ++c) {
        yc[x].push_back(g.range(-2, height + 2));
      }
      std::sort(yc[x].begin(), yc[x].end());
    }
    int bl = g.range(-20, 20);
    int bb = g.range(-20, 20);
    TBOX nbox(static_cast<TDimension>(bl), static_cast<TDimension>(bb), static_cast<TDimension>(bl + width),
              static_cast<TDimension>(bb + height));
    DENORM nl;
    int tw = g.range(10, 300);
    int th = g.range(10, 300);
    nl.SetupNonLinear(g.ri(2) == 0 ? nullptr : &chain[0], nbox, static_cast<float>(tw), static_cast<float>(th),
                      0.5f, 64.0f, xc, yc);
    text += " nl " + hex64(denorm_hash(nl)) + " " + hex64(probe_hash(nl, nbox, g));
    lines.push_back(text);
  }
  emit(out, "denorm_random", lines);
}

void build_unicharset(UNICHARSET *u, bool with_case, Rng &g) {
  if (with_case) {
    const char *chars[] = {"a", "A", "1", "-", ".", "(", ")", "b", "B", "g", "Q"};
    for (const char *c : chars) {
      u->unichar_insert(c);
    }
    const int first = SPECIAL_UNICHAR_CODES_COUNT;
    for (int i = 0; i < 11; ++i) {
      u->set_script(first + i, i < 2 || i > 6 ? "Latin" : "Common");
    }
    for (int i : {0, 1, 7, 8, 9, 10}) {
      u->set_isalpha(first + i, true);
    }
    u->set_islower(first + 0, true);
    u->set_islower(first + 7, true);
    u->set_islower(first + 9, true);
    u->set_isupper(first + 1, true);
    u->set_isupper(first + 8, true);
    u->set_isupper(first + 10, true);
  } else {
    const char *chars[] = {"\xE6\xBC\xA2", "\xE5\xAD\x97", "\xE3\x81\x82"};
    for (const char *c : chars) {
      u->unichar_insert(c);
    }
    const int first = SPECIAL_UNICHAR_CODES_COUNT;
    for (int i = 0; i < 3; ++i) {
      u->set_script(first + i, "Han");
      u->set_isalpha(first + i, true);
    }
  }
  for (int id = 0; id < static_cast<int>(u->size()); ++id) {
    int min_bottom = g.ri(60);
    int max_bottom = min_bottom + g.ri(60);
    int min_top = 60 + g.ri(120);
    int max_top = min_top + g.ri(60);
    u->set_top_bottom(id, min_bottom, max_bottom, min_top, max_top);
  }
  u->post_load_setup();
}

void run_xheight(std::ostream &out) {
  out << "XHEIGHT\n";
  Rng g{UINT64_C(0x5EED)};
  Blocks blocks;
  Lines lines;
  for (int set = 0; set < 3; ++set) {
    UNICHARSET u;
    if (set < 2) {
      build_unicharset(&u, set == 0, g);
    } else {
      // No top and bottom information: XHeightRange accepts anything.
      u.unichar_insert("a");
      u.post_load_setup();
    }
    lines.push_back("U " + N(set) + " " + N(u.top_bottom_useful() ? 1 : 0) + " " +
                    N(u.script_has_upper_lower() ? 1 : 0) + " " + N(u.size()));
    for (int i = 0; i < 200; ++i) {
      DENORM d;
      int use_rot = g.ri(2);
      FCOORD rot = kRotations[g.ri(5)];
      int sy = g.range(1, 40);
      int bi = g.range(0, 3);
      BLOCK *block = bi < 3 ? blocks.b[bi] : nullptr;
      int oy = g.range(-50, 50);
      d.SetupNormalization(block, use_rot != 0 ? &rot : nullptr, nullptr, 17.0f, static_cast<float>(oy), 1.0f,
                           sy / 8.0f, 0.0f, static_cast<float>(kBlnBaselineOffset));
      int id = g.range(0, static_cast<int>(u.size()) - 1);
      int left = g.range(-20, 100);
      int width = g.range(1, 60);
      int bottom = g.range(-30, 280);
      int height = g.range(1, 150);
      TBOX bbox(static_cast<TDimension>(left), static_cast<TDimension>(bottom),
                static_cast<TDimension>(left + width), static_cast<TDimension>(bottom + height));
      float mn;
      float mx;
      float ys;
      d.XHeightRange(id, u, bbox, &mn, &mx, &ys);
      lines.push_back(N(set) + " " + N(i) + " " + N(id) + " " + box_text(bbox) + " " + hex32(fbits(mn)) + " " +
                      hex32(fbits(mx)) + " " + hex32(fbits(ys)));
    }
  }
  emit(out, "xheight", lines);
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 4) {
    std::cerr << "usage: harness BINARIZE_DIR WERD_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("BLOBS_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path werd = argv[2];
  fs::path out_dir = argv[3];
  fs::create_directories(out_dir);
  std::ofstream out(out_dir / "blobs-expected.txt");

  int images = 0;
  uint64_t seed = 1;
  // The synthetic page images of the werd harness, then the binarized corpus pages.
  std::vector<std::string> names;
  if (fs::exists(werd / "synthetic")) {
    for (const auto &e : fs::directory_iterator(werd / "synthetic")) {
      if (e.is_regular_file() && e.path().extension() == ".pnm") {
        names.push_back("synthetic/" + e.path().filename().string());
      }
    }
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    Pix *bin = pixRead((werd / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image(out, name, bin, seed++);
    ++images;
    pixDestroy(&bin);
  }
  names.clear();
  if (fs::exists(binarize)) {
    for (const auto &e : fs::directory_iterator(binarize)) {
      std::string name = e.path().filename().string();
      if (e.is_regular_file() && e.path().extension() == ".pnm" && name.rfind("rect__", 0) != 0 &&
          name.size() > 7 && name.compare(name.size() - 7, 7, "__0.pnm") == 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image(out, "binarize/" + name, bin, seed++);
    ++images;
    pixDestroy(&bin);
  }

  out << "STANDALONE\n";
  run_polygons(out);
  run_crossed(out);
  run_denorm_cases(out);
  run_denorm_random(out);
  run_xheight(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
