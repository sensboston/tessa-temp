// Native reference for ccstruct geometry. All operations call upstream types.
#include "points.h"
#include "rect.h"
#include "mod128.h"
#include "quadratc.h"
#include <cstdint>
#include <cstring>
#include <fstream>
#include <iomanip>

using namespace tesseract;
static uint32_t state = 0x12345678;
static uint32_t next() { state = state * 1664525u + 1013904223u; return state; }
static int16_t coord() { return static_cast<int16_t>(next() >> 16); }
static uint32_t bits(float f) { uint32_t v; std::memcpy(&v, &f, 4); return v; }
static uint64_t bits(double f) { uint64_t v; std::memcpy(&v, &f, 8); return v; }
static void out(std::ostream &s, ICOORD a) { s << ' ' << a.x() << ' ' << a.y(); }
static void out(std::ostream &s, FCOORD a) { s << ' ' << bits(a.x()) << ' ' << bits(a.y()); }
static void out(std::ostream &s, TBOX a) { s << ' ' << a.left() << ' ' << a.bottom() << ' ' << a.right() << ' ' << a.top(); }
int main(int argc, char **argv) {
  if (argc != 2) return 1;
  std::ofstream s(argv[1]);
  for (int i = 0; i < 10000; ++i) {
    int16_t x1 = coord(), y1 = coord(), x2 = coord(), y2 = coord();
    int16_t x3 = coord(), y3 = coord(), x4 = coord(), y4 = coord();
    if (i % 97 == 0) { x1 = INT16_MIN; y1 = INT16_MAX; }
    if (i % 101 == 0) { x2 = 0; y2 = 0; }
    ICOORD a(x1, y1), b(x2, y2);
    FCOORD f(x3 / 16.0f, y3 / 16.0f), g(x4 / 16.0f, y4 / 16.0f);
    if (i % 103 == 0) f = FCOORD(-1.0f, 0.0f);
    if (i % 107 == 0) f = FCOORD(-1.0f, -0.0000001f);
    if (i % 109 == 0) f = FCOORD(1.0f, 0.0000001f);
    TBOX p(ICOORD(x1, y1), ICOORD(x2, y2));
    TBOX q(ICOORD(x3, y3), ICOORD(x4, y4));
    if (i % 31 == 0) p = TBOX(x1, y1, x1, y1);
    if (i % 37 == 0) q = TBOX();
    s << i;
    out(s, a + b); out(s, a - b); out(s, !a); out(s, -a);
    s << ' ' << bits(a.angle()) << ' ' << bits(f.angle());
    s << ' ' << (a % b) << ' ' << (a * b) << ' ' << bits(a.sqlength()) << ' ' << bits(a.pt_to_pt_sqdist(b));
    ICOORD major_step, minor_step; int major, minor;
    a.setup_render(&major_step, &minor_step, &major, &minor);
    out(s, major_step); out(s, minor_step); s << ' ' << major << ' ' << minor;
    out(s, f + g); out(s, f - g); out(s, !f); out(s, -f);
    s << ' ' << bits(f % g) << ' ' << bits(f * g) << ' ' << bits(f.sqlength()) << ' ' << bits(f.length());
    FCOORD rotated = f; rotated.rotate(g); out(s, rotated); rotated.unrotate(g); out(s, rotated);
    FCOORD normalized = f; bool ok = normalized.normalise(); s << ' ' << ok; out(s, normalized);
    DIR128 da(f), db(g); s << ' ' << static_cast<int>(da.get_dir()) << ' ' << static_cast<int>(db.get_dir()) << ' ' << static_cast<int>(da - db) << ' ' << static_cast<int>((da + db).get_dir());
    s << ' ' << p.null_box() << ' ' << p.width() << ' ' << p.height() << ' ' << p.area();
    s << ' ' << p.overlap(q) << ' ' << p.contains(q) << ' ' << p.major_overlap(q) << ' ' << p.x_overlap(q) << ' ' << p.y_overlap(q) << ' ' << p.major_x_overlap(q) << ' ' << p.major_y_overlap(q);
    s << ' ' << p.x_gap(q) << ' ' << p.y_gap(q) << ' ' << bits(p.overlap_fraction(q)) << ' ' << bits(p.x_overlap_fraction(q)) << ' ' << bits(p.y_overlap_fraction(q));
    out(s, p.intersection(q)); out(s, p.bounding_union(q));
    TBOX u = p; u += q; out(s, u); u = p; u &= q; out(s, u);
    QUAD_COEFFS c(0.125, 0.25f, -3.0f); s << ' ' << bits(c.y(f.x())); c.move(a); s << ' ' << bits(c.b) << ' ' << bits(c.c);
    s << ' ' << static_cast<int>(f.to_direction());
    out(s, a * static_cast<int16_t>(3)); out(s, a / static_cast<int16_t>(3));
    ICOORD ir = a; ir.rotate(FCOORD(0.6f, 0.8f)); out(s, ir);
    ICOORD shrink; shrink.set_with_shrink(static_cast<int>(x1) * 7, static_cast<int>(y1) * 7); out(s, shrink);
    out(s, f * 0.5f); out(s, f / 2.0f);
    s << ' ' << bits(f.pt_to_pt_sqdist(g)) << ' ' << bits(f.pt_to_pt_dist(g));
    s << ' ' << p.x_middle() << ' ' << p.y_middle() << ' ' << p.contains(f);
    s << ' ' << p.x_almost_equal(q, 100) << ' ' << p.almost_equal(q, 100);
    TBOX moved = p; moved.move(ICOORD(3, -4)); out(s, moved);
    moved = p; moved.move(FCOORD(0.25f, -0.25f)); out(s, moved);
    moved = p; moved.scale(0.5f); out(s, moved);
    moved = p; moved.scale(FCOORD(0.5f, 0.25f)); out(s, moved);
    moved = p; moved.pad(3, -2); out(s, moved);
    moved = p; moved.rotate(FCOORD(0.6f, 0.8f)); out(s, moved);
    moved = p; moved.rotate_large(FCOORD(0.6f, 0.8f)); out(s, moved);
    moved = p; moved.move_bottom_edge(-1); moved.move_left_edge(2); moved.move_right_edge(3); moved.move_top_edge(-4); out(s, moved);
    s << ' ' << (a == b) << ' ' << (a != b) << ' ' << bits(a.length()) << ' ' << bits(a.pt_to_pt_dist(b));
    s << ' ' << (f == g) << ' ' << (f != g) << ' ' << bits(FCOORD::angle_from_direction(f.to_direction()));
    if (g.sqlength() > 0.0f) out(s, f.nearest_pt_on_line(f, g));
    else out(s, f);
    out(s, TBOX(f));
    out(s, p.botleft()); out(s, p.botright()); out(s, p.topleft()); out(s, p.topright());
    moved.set_to_given_coords(x1, y1, x2, y2); out(s, moved);
    DIR128 direct(x1), direct2(x2);
    direct += direct2;
    s << ' ' << static_cast<int>(direct.get_dir());
    s << '\n';
  }
}
