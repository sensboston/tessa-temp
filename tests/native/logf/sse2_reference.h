// Diagnostic port of Arm optimized-routines math/scalar/ha/logf.c and logf_data.c,
// commit 414526d7a12976a70f882082ed25d8c8752fea35, using separate SSE2 operations.
// Copyright (c) 2017-2026, Arm Limited. MIT: docs/licenses/Arm-logf-MIT.txt.
// Never an oracle: the harness verifies this against real glibc SSE2 on every input.
#pragma once

// glibc e_logf.c / Arm logf.c, without contraction, for compact failure diagnostics.
static float LogfSse2Reference(float x) {
  static const double table[] = {

        1.398907162146528, -0.33569133332882284,
        1.3403141896637998, -0.2929040563774074,
        1.286432210124115, -0.2518726580937369,
        1.2367150214269895, -0.21245868807117255,
        1.1906977166711752, -0.17453945183745634,
        1.1479821020556429, -0.1380057072319758,
        1.1082251448272158, -0.10275976698545139,
        1.0711297413057381, -0.06871392447020525,
        1.036437278977283, -0.0357891387398228,
        1.0, 0.0,
        0.9492859795739057, 0.05204517742929496,
        0.8951049428609004, 0.11081431298787942,
        0.8476821620351103, 0.1652495223695143,
        0.8050314851692001, 0.21687389031699977,
        0.7664671008843108, 0.2659635028121397,
        0.731428603316328, 0.3127556664073557,
  };
  uint32_t ix;
  std::memcpy(&ix, &x, 4);
  if (ix == 0x3f800000u) {
    return 0.0f;
  }
  if (ix - 0x00800000u >= 0x7f000000u) {
    uint32_t special = 0;
    if (ix * 2 == 0) {
      special = 0xff800000u;
    } else if (ix == 0x7f800000u) {
      return x;
    } else if ((ix & 0x80000000u) != 0 || ix * 2 >= 0xff000000u) {
      special = (ix & 0x7fffffffu) > 0x7f800000u ? ix | 0x00400000u : 0xffc00000u;
    } else {
      x *= 8388608.0f;
      std::memcpy(&ix, &x, 4);
      ix -= 23u << 23;
    }
    if (special != 0) {
      std::memcpy(&x, &special, 4);
      return x;
    }
  }
  uint32_t tmp = ix - 0x3f330000u;
  int i = (tmp >> 19) % 16;
  int k = static_cast<int32_t>(tmp) >> 23;
  uint32_t iz = ix - (tmp & 0xff800000u);
  float zf;
  std::memcpy(&zf, &iz, 4);
  double z = zf;
  double r = z * table[i * 2] - 1.0;
  double y0 = table[i * 2 + 1] + k * 0.6931471805599453;
  double r2 = r * r;
  double y = 0.333456765744066 * r + -0.4999997485802103;
  y = -0.25089342214237154 * r2 + y;
  y = y * r2 + (y0 + r);
  return static_cast<float>(y);
}
