// Native fitting reference for Tesseract 5.5.5.
//
// Every output calls upstream implementations from linlsq.cpp, quadlsq.cpp, quspline.cpp,
// detlinefit.cpp, dppoint.cpp and sortflts.cpp. There are 3,000 LCG scenarios for each class
// or free-function family. Floating-point results are serialized by their IEEE bit patterns.
// Keep the scenario construction and output field order in step with
// tests/Tesseract.Managed.Tests/CCStruct/FittingDifferentialTests.cs.
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iomanip>
#include <limits>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

#include "detlinefit.h"
#include "dppoint.h"
#include "linlsq.h"
#include "quadlsq.h"
#include "quspline.h"
#include "sortflts.h"

using namespace tesseract;

namespace {

constexpr int kScenarios = 3000;

struct Rng {
  uint64_t state;
  uint32_t next() {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
  }
  uint32_t r(uint32_t n) {
    return next() % n;
  }
  int ri(int n) {
    return static_cast<int>(next() % static_cast<uint32_t>(n));
  }
};

Rng make_rng(int scenario, int class_id) {
  Rng rng{static_cast<uint64_t>(scenario + 1) * UINT64_C(0x9E3779B97F4A7C15) +
          static_cast<uint64_t>(class_id + 1) * UINT64_C(0xD1B54A32D192ED03) + UINT64_C(0x1234567)};
  rng.next();
  rng.next();
  return rng;
}

uint64_t dbits(double value) {
  uint64_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

uint32_t fbits(float value) {
  uint32_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

void put_double(std::ostream &stream, double value) {
  stream << ' ' << std::hex << std::setw(16) << std::setfill('0') << dbits(value) << std::dec
         << std::setfill(' ');
}

void put_float(std::ostream &stream, float value) {
  stream << ' ' << std::hex << std::setw(8) << std::setfill('0') << fbits(value) << std::dec
         << std::setfill(' ');
}

struct Sample {
  double x;
  double y;
};

std::vector<Sample> make_samples(Rng *rng, int scenario) {
  int kind = scenario % 8;
  int count = static_cast<int>(rng->r(25));
  if (scenario % 17 == 0) {
    count = 0;
  } else if (scenario % 17 == 1) {
    count = 1;
  } else if (scenario % 17 == 2) {
    count = 2;
  }
  int base_x = rng->ri(81) - 40;
  int base_y = rng->ri(81) - 40;
  std::vector<Sample> points;
  points.reserve(count);
  for (int index = 0; index < count; ++index) {
    int raw_x = rng->ri(801) - 400;
    int raw_y = rng->ri(801) - 400;
    int x = raw_x;
    int y = raw_y;
    switch (kind) {
      case 0:
        y = base_y;
        break;
      case 1:
        x = base_x;
        break;
      case 2:
        y = 2 * raw_x + base_y;
        break;
      case 3:
        y = base_y + (index == count / 2 ? 1000 : 0);
        break;
      case 4:
        x = base_x + index / 3;
        y = base_y + 2 * (index / 3);
        break;
      case 5:
        x = base_x;
        y = base_y;
        break;
      default:
        break;
    }
    points.push_back({x / 8.0, y / 8.0});
  }
  return points;
}

void run_llsq(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 0);
  std::vector<Sample> points = make_samples(&rng, scenario);
  const double weights[] = {0.25, 0.5, 1.5, 2.0};
  LLSQ llsq;
  std::vector<Sample> removable;
  for (size_t index = 0; index < points.size(); ++index) {
    const Sample &point = points[index];
    if (scenario % 3 == 0 && index % 5 == 0) {
      llsq.add(point.x, point.y, weights[rng.r(4)]);
    } else {
      llsq.add(point.x, point.y);
      removable.push_back(point);
    }
  }
  LLSQ other;
  int extra_count = static_cast<int>(rng.r(5));
  for (int index = 0; index < extra_count; ++index) {
    double x = (rng.ri(401) - 200) / 8.0;
    double y = (rng.ri(401) - 200) / 8.0;
    other.add(x, y);
  }
  llsq.add(other);
  int remove_count = static_cast<int>(rng.r(static_cast<uint32_t>(removable.size() + 1)));
  for (int index = 0; index < remove_count; ++index) {
    size_t remove_index = rng.r(static_cast<uint32_t>(removable.size()));
    llsq.remove(removable[remove_index].x, removable[remove_index].y);
    removable.erase(removable.begin() + remove_index);
  }
  double gradient = llsq.m();
  double constant = llsq.c(gradient);
  FCOORD orthogonal = scenario % 3 == 0 ? FCOORD(1.0f, 0.0f)
                     : scenario % 3 == 1 ? FCOORD(0.0f, 1.0f)
                                         : FCOORD(1.0f, 2.0f);
  FCOORD mean = llsq.mean_point();
  // vector_fit calls glibc atan2, cos and sin; the C# port uses CoreMath (correctly rounded).
  // The two float results are compared bit for bit.
  FCOORD fit = llsq.vector_fit();
  std::ostringstream line;
  line << "L " << scenario << ' ' << llsq.count();
  put_double(line, gradient);
  put_double(line, constant);
  put_double(line, llsq.rms(gradient, constant));
  put_double(line, llsq.pearson());
  put_double(line, llsq.covariance());
  put_double(line, llsq.x_variance());
  put_double(line, llsq.y_variance());
  put_float(line, mean.x());
  put_float(line, mean.y());
  put_double(line, llsq.rms_orth(orthogonal));
  put_float(line, fit.x());
  put_float(line, fit.y());
  output << line.str() << '\n';
}

void run_qlsq(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 1);
  std::vector<Sample> points = make_samples(&rng, scenario);
  QLSQ qlsq;
  std::vector<Sample> remaining = points;
  for (const Sample &point : points) {
    qlsq.add(point.x, point.y);
  }
  int remove_count = static_cast<int>(rng.r(static_cast<uint32_t>(remaining.size() + 1)));
  for (int index = 0; index < remove_count; ++index) {
    size_t remove_index = rng.r(static_cast<uint32_t>(remaining.size()));
    qlsq.remove(remaining[remove_index].x, remaining[remove_index].y);
    remaining.erase(remaining.begin() + remove_index);
  }
  std::ostringstream line;
  line << "Q " << scenario << ' ' << qlsq.count();
  for (int degree = 0; degree <= 3; ++degree) {
    qlsq.fit(degree);
    put_double(line, qlsq.get_a());
    put_double(line, qlsq.get_b());
    put_double(line, qlsq.get_c());
  }
  if (scenario % 5 == 0) {
    qlsq.clear();
    for (size_t index = 0; index < remaining.size(); index += 2) {
      qlsq.add(remaining[index].x, remaining[index].y);
    }
    qlsq.fit(2);
    line << ' ' << qlsq.count();
    put_double(line, qlsq.get_a());
    put_double(line, qlsq.get_b());
    put_double(line, qlsq.get_c());
  } else {
    line << " -1";
  }
  output << line.str() << '\n';
}

void run_qspline(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 2);
  int segment_count = 1 + static_cast<int>(rng.r(4));
  std::vector<int> xstarts(segment_count + 1);
  xstarts[0] = rng.ri(101) - 50;
  for (int segment = 0; segment < segment_count; ++segment) {
    xstarts[segment + 1] = xstarts[segment] + 8 + static_cast<int>(rng.r(17));
  }
  int kind = scenario % 8;
  int base_y = rng.ri(81) - 40;
  std::vector<int> xpoints;
  std::vector<int> ypoints;
  for (int segment = 0; segment < segment_count; ++segment) {
    int interval = xstarts[segment + 1] - xstarts[segment];
    int point_count = 2 + static_cast<int>(rng.r(5));
    for (int index = 0; index < point_count; ++index) {
      int x = xstarts[segment] + (index + 1) * interval / (point_count + 1);
      int raw_y = rng.ri(201) - 100;
      int relative_x = x - xstarts[0];
      int y = raw_y;
      if (kind == 0) {
        y = base_y;
      } else if (kind == 1) {
        y = base_y + 2 * relative_x;
      } else if (kind == 2) {
        y = base_y + relative_x * relative_x / 16;
      } else if (kind == 3) {
        y = base_y + raw_y / 8 + (index == point_count / 2 ? 250 : 0);
      }
      xpoints.push_back(x);
      ypoints.push_back(y);
    }
  }
  int degree = scenario % 3;
  QSPLINE spline(xstarts.data(), segment_count, xpoints.data(), ypoints.data(),
                 static_cast<int>(xpoints.size()), degree);
  QSPLINE copied(spline);
  copied.move(ICOORD(3, -2));
  std::vector<double> coeffs(segment_count * 3);
  for (int segment = 0; segment < segment_count; ++segment) {
    coeffs[segment * 3] = (rng.ri(17) - 8) / 4096.0;
    coeffs[segment * 3 + 1] = (rng.ri(33) - 16) / 16.0;
    coeffs[segment * 3 + 2] = (rng.ri(65) - 32) / 8.0;
  }
  QSPLINE direct(segment_count, xstarts.data(), coeffs.data());
  int end_x = xstarts.back();
  std::vector<int> other_xstarts = {xstarts.front(), xstarts.front() + 1, end_x, end_x + 1};
  std::vector<double> other_coeffs(9, 0.0);
  QSPLINE other(3, other_xstarts.data(), other_coeffs.data());
  bool overlaps = spline.overlap(&other, 0.25);
  double forward_step = spline.step(xstarts.front(), end_x);
  double reverse_step = spline.step(end_x, xstarts.front());
  std::vector<double> queries = {static_cast<double>(xstarts.front() - 3),
                                 static_cast<double>(xstarts.front()),
                                 xstarts.front() + 0.5};
  for (int boundary : xstarts) {
    queries.push_back(static_cast<double>(boundary));
  }
  queries.push_back(static_cast<double>(end_x + 3));
  std::vector<double> fitted_values;
  std::vector<double> copied_values;
  std::vector<double> direct_values;
  for (double x : queries) {
    fitted_values.push_back(spline.y(x));
    copied_values.push_back(copied.y(x + 3.0));
    direct_values.push_back(direct.y(x));
  }
  spline.extrapolate(0.25, xstarts.front() - 5, end_x + 5);
  std::ostringstream line;
  line << "S " << scenario << ' ' << segment_count << ' ' << degree << ' ' << overlaps;
  put_double(line, forward_step);
  put_double(line, reverse_step);
  for (double value : fitted_values) {
    put_double(line, value);
  }
  for (double value : copied_values) {
    put_double(line, value);
  }
  for (double value : direct_values) {
    put_double(line, value);
  }
  put_double(line, spline.y(xstarts.front() - 5));
  put_double(line, spline.y(end_x + 5));
  output << line.str() << '\n';
}

void run_detlinefit(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 3);
  int count = static_cast<int>(rng.r(25));
  if (scenario % 19 == 0) {
    count = 0;
  } else if (scenario % 19 == 1) {
    count = 1;
  } else if (scenario % 19 == 2) {
    count = 2;
  }
  int kind = scenario % 6;
  int base_x = rng.ri(101) - 50;
  int base_y = rng.ri(101) - 50;
  std::vector<ICOORD> points;
  std::vector<int> halfwidths;
  points.reserve(count);
  halfwidths.reserve(count);
  DetLineFit fitter;
  for (int index = 0; index < count; ++index) {
    int raw_x = rng.ri(2001) - 1000;
    int raw_y = rng.ri(2001) - 1000;
    int x = raw_x;
    int y = raw_y;
    if (kind == 0) {
      x = base_x + index * 13;
      y = base_y;
    } else if (kind == 1) {
      x = base_x;
      y = base_y + index * 13;
    } else if (kind == 2) {
      x = base_x + index * 13;
      y = base_y + index * 26;
    } else if (kind == 3) {
      x = base_x + index * 13;
      y = base_y + (index == count / 2 ? 500 : 0) + raw_y % 5;
    } else if (kind == 4) {
      x = base_x + index / 2;
      y = base_y + 2 * (index / 2);
    }
    ICOORD point(static_cast<int16_t>(x), static_cast<int16_t>(y));
    int halfwidth = index % 3 == 0 ? static_cast<int>(rng.r(6)) : 0;
    points.push_back(point);
    halfwidths.push_back(halfwidth);
    fitter.Add(point, halfwidth);
  }
  if (points.size() > 2 && points.front() == points.back()) {
    points.back().set_x(static_cast<int16_t>(points.back().x() + 1));
    fitter.Clear();
    for (size_t index = 0; index < points.size(); ++index) {
      fitter.Add(points[index], halfwidths[index]);
    }
  }
  int skip_first = static_cast<int>(rng.r(3));
  int skip_last = static_cast<int>(rng.r(3));
  ICOORD fit_start;
  ICOORD fit_end;
  double fit_error = fitter.Fit(skip_first, skip_last, &fit_start, &fit_end);
  FCOORD direction = kind == 0 ? FCOORD(1.0f, 0.0f)
                       : kind == 1 ? FCOORD(0.0f, 1.0f)
                       : kind == 2 ? FCOORD(1.0f, 2.0f)
                                   : FCOORD(0.8f, 0.6f);
  double min_dist = scenario % 4 == 0 ? -20.0 : -1000000.0;
  double max_dist = scenario % 4 == 0 ? 20.0 : 1000000.0;
  ICOORD constrained_point;
  double constrained_error = fitter.ConstrainedFit(direction, min_dist, max_dist, false,
                                                    &constrained_point);
  bool enough = fitter.SufficientPointsForIndependentFit();
  float gradient;
  float constant;
  double legacy_error = fitter.Fit(&gradient, &constant);
  float constrained_constant;
  double legacy_constrained_error = fitter.ConstrainedFit(gradient, &constrained_constant);
  bool enough_after = fitter.SufficientPointsForIndependentFit();
  fitter.Clear();
  ICOORD empty_start;
  ICOORD empty_end;
  double empty_error = fitter.Fit(&empty_start, &empty_end);
  std::ostringstream line;
  line << "DET " << scenario << ' ' << count << ' ' << skip_first << ' ' << skip_last;
  line << ' ' << fit_start.x() << ' ' << fit_start.y() << ' ' << fit_end.x() << ' ' << fit_end.y();
  put_double(line, fit_error);
  line << ' ' << constrained_point.x() << ' ' << constrained_point.y();
  put_double(line, constrained_error);
  line << ' ' << enough;
  put_float(line, gradient);
  put_float(line, constant);
  put_double(line, legacy_error);
  put_float(line, constrained_constant);
  put_double(line, legacy_constrained_error);
  line << ' ' << enough_after << ' ' << empty_start.x() << ' ' << empty_start.y()
       << ' ' << empty_end.x() << ' ' << empty_end.y();
  put_double(line, empty_error);
  output << line.str() << '\n';
}

void run_dppoint(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 4);
  int size = static_cast<int>(rng.r(41));
  if (scenario % 29 == 0) {
    size = 0;
  } else if (scenario % 29 == 1) {
    size = 1;
  }
  int min_step = 1 + static_cast<int>(rng.r(7));
  int max_step = min_step + static_cast<int>(rng.r(9));
  if (scenario % 11 == 0) {
    min_step = size;
  }
  if (scenario % 13 == 0) {
    max_step = min_step - 1;
  }
  std::vector<DPPoint> points(size);
  for (int index = 0; index < size; ++index) {
    points[index].AddLocalCost(static_cast<int>(rng.r(301)));
    if (index % 4 == 0) {
      points[index].AddLocalCost(static_cast<int>(rng.r(51)));
    }
  }
  DPPoint *best = DPPoint::Solve(min_step, max_step, false, &DPPoint::CostWithVariance,
                                 size, points.data());
  int best_index = best == nullptr ? -1 : static_cast<int>(best - points.data());
  std::ostringstream line;
  line << "DP " << scenario << ' ' << size << ' ' << min_step << ' ' << max_step << ' ' << best_index;
  for (int index = 0; index < size; ++index) {
    int previous_index = points[index].best_prev() == nullptr
                             ? -1
                             : static_cast<int>(points[index].best_prev() - points.data());
    line << ' ' << points[index].total_cost() << ' ' << points[index].Pathlength() << ' '
         << previous_index;
  }
  output << line.str() << '\n';
}

void run_median(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 5);
  int double_count = 1 + static_cast<int>(rng.r(40));
  std::vector<double> doubles;
  doubles.reserve(double_count);
  for (int index = 0; index < double_count; ++index) {
    int raw = rng.ri(2001) - 1000;
    double value = raw / 128.0;
    if (scenario % 4 == 0) {
      value = (index % 2 == 0 ? -3.1 : 3.1) + raw / 2048.0;
    }
    doubles.push_back(value);
  }
  int float_count = 1 + static_cast<int>(rng.r(40));
  std::vector<float> floats;
  floats.reserve(float_count);
  for (int index = 0; index < float_count; ++index) {
    int raw = rng.ri(2001) - 1000;
    float value = raw / 128.0f;
    if (scenario % 4 == 0) {
      value = (index % 2 == 0 ? -3.1f : 3.1f) + raw / 2048.0f;
    }
    floats.push_back(value);
  }
  int int_count = 1 + static_cast<int>(rng.r(40));
  std::vector<int> integers;
  integers.reserve(int_count);
  for (int index = 0; index < int_count; ++index) {
    int raw = rng.ri(2001) - 1000;
    if (scenario % 4 == 0) {
      raw = index % 2 == 0 ? -179 + raw % 5 : 179 + raw % 5;
    }
    integers.push_back(raw);
  }
  double double_median = MedianOfCircularValues(6.283185307179586, doubles);
  float float_median = MedianOfCircularValues(6.2831855f, floats);
  int int_median = MedianOfCircularValues(360, integers);
  std::ostringstream line;
  line << "MED " << scenario << ' ' << doubles.size();
  put_double(line, double_median);
  for (double value : doubles) {
    put_double(line, value);
  }
  line << ' ' << floats.size();
  put_float(line, float_median);
  for (float value : floats) {
    put_float(line, value);
  }
  line << ' ' << integers.size() << ' ' << int_median;
  for (int value : integers) {
    line << ' ' << value;
  }
  output << line.str() << '\n';
}

void run_sorted_floats(std::ofstream &output, int scenario) {
  Rng rng = make_rng(scenario, 6);
  SORTED_FLOATS values;
  std::vector<int> keys;
  bool can_remove = false;
  auto add = [&](float value, int key) {
    bool was_empty = keys.empty();
    values.add(value, key);
    keys.push_back(key);
    can_remove = !was_empty;
  };
  auto remove = [&](int key) {
    // ELIST_ITERATOR::extract leaves current null after a successful remove. A subsequent
    // remove must first reposition the iterator; add() does that via move_to_first(). Keep this
    // randomized harness within the defined-use contract while still testing missing-key scans.
    if (keys.size() >= 2 && can_remove) {
      values.remove(key);
      auto found = std::find(keys.begin(), keys.end(), key);
      if (found != keys.end()) {
        keys.erase(found);
        can_remove = false;
      }
    }
  };
  int count = static_cast<int>(rng.r(51));
  for (int index = 0; index < count; ++index) {
    int raw = rng.ri(201) - 100;
    if (index % 4 == 0) {
      raw = index % 5 - 2;
    }
    int key = rng.ri(13) - 6;
    add(raw / 8.0f, key);
  }
  int remove_count = static_cast<int>(rng.r(31));
  for (int index = 0; index < remove_count; ++index) {
    remove(rng.ri(13) - 6);
  }
  int operations = static_cast<int>(rng.r(21));
  for (int index = 0; index < operations; ++index) {
    if (rng.r(3) == 0) {
      remove(rng.ri(13) - 6);
    } else {
      int raw = rng.ri(201) - 100;
      if (index % 4 == 0) {
        raw = index % 5 - 2;
      }
      add(raw / 8.0f, rng.ri(13) - 6);
    }
  }
  int length = static_cast<int>(keys.size());
  std::ostringstream line;
  line << "SORT " << scenario << ' ' << length;
  for (int index = 0; index < length; ++index) {
    put_float(line, values[index]);
  }
  output << line.str() << '\n';
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 2) {
    return 1;
  }
  std::ofstream output(argv[1]);
  if (!output) {
    return 2;
  }
  for (int scenario = 0; scenario < kScenarios; ++scenario) {
    run_llsq(output, scenario);
    run_qlsq(output, scenario);
    run_qspline(output, scenario);
    run_detlinefit(output, scenario);
    run_dppoint(output, scenario);
    run_median(output, scenario);
    run_sorted_floats(output, scenario);
  }
  return output.good() ? 0 : 3;
}
