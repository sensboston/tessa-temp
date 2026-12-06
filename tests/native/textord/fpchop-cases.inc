using ChopPoint = std::array<int, 2>;

struct ChopShape {
  std::string name;
  std::vector<std::vector<ChopPoint>> paths;
};

struct ChopBoundary {
  std::string name;
  int offset;
  float pitch_error;
};

void trace_fpchop(const std::string &message) {
  const char *enabled = std::getenv("TESS_FPCHOP_TRACE");
  if (enabled != nullptr && enabled[0] != '\0') {
    std::cerr << "fpchop trace: " << message << '\n';
  }
}

const std::vector<ChopShape> &chop_shapes() {
  static const std::vector<ChopShape> shapes = {
      {"rectangle", {{{2, 0}, {10, 0}, {10, 8}, {2, 8}}}},
      {"l_shape", {{{2, 0}, {10, 0}, {10, 3}, {6, 3}, {6, 8}, {2, 8}}}},
      {"multi_runs", {{{2, 0}, {10, 0}, {10, 2}, {4, 2}, {4, 4}, {10, 4}, {10, 6}, {2, 6}}}},
      // This right-starting contour has two separated leftmost runs, probing scan-start ties.
      {"notch_min_runs", {{{10, 0}, {10, 8}, {2, 8}, {2, 6}, {8, 6}, {8, 2}, {2, 2}, {2, 0}}}},
      {"hole", {{{2, 0}, {10, 0}, {10, 8}, {2, 8}}, {{4, 2}, {4, 6}, {8, 6}, {8, 2}}}},
  };
  return shapes;
}

const std::vector<ChopBoundary> &chop_boundaries() {
  // Every chop coordinate is left_edge (2) + offset. left_plus_pitch_error2 hits equality in the
  // early-return guard; repeated leftmost x values exercise the scan's cyclic start-point handling.
  static const std::vector<ChopBoundary> boundaries = {
      {"one_pixel_outside", -1, 0.0f},
      {"left_edge", 0, 0.0f},
      {"one_pixel_inside", 1, 0.0f},
      {"one_pixel_inside_error2", 1, 2.0f},
      {"left_plus_pitch_error1", 1, 1.0f},
      {"left_plus_pitch_error2", 2, 2.0f},
      {"left_plus_pitch_error5", 5, 5.0f},
      {"middle_error0", 4, 0.0f},
      {"middle_error_half", 4, 0.5f},
      {"right_edge", 8, 1.0f},
      {"outside_right", 9, 0.0f},
  };
  return boundaries;
}

C_OUTLINE *polygon_outline(const std::vector<ChopPoint> &vertices) {
  std::vector<DIR128> directions;
  for (size_t index = 0; index < vertices.size(); ++index) {
    const ChopPoint &from = vertices[index];
    const ChopPoint &to = vertices[(index + 1) % vertices.size()];
    const int dx = to[0] - from[0];
    const int dy = to[1] - from[1];
    if ((dx == 0) == (dy == 0)) {
      throw std::runtime_error("fixed-chop polygon edges must be nonzero and axis-aligned");
    }
    const int chain_code = dx > 0 ? 2 : dx < 0 ? 0 : dy > 0 ? 3 : 1;
    const int count = std::abs(dx) + std::abs(dy);
    for (int step = 0; step < count; ++step) {
      directions.emplace_back(static_cast<int16_t>(chain_code << (DIRBITS - 2)));
    }
  }
  return new C_OUTLINE(ICOORD(vertices[0][0], vertices[0][1]), directions.data(),
                       static_cast<int16_t>(directions.size()));
}

C_BLOB *chop_blob(const ChopShape &shape) {
  C_OUTLINE_LIST outlines;
  C_OUTLINE_IT it(&outlines);
  for (const std::vector<ChopPoint> &path : shape.paths) {
    it.add_to_end(polygon_outline(path));
  }
  return new C_BLOB(&outlines);
}

C_OUTLINE *extract_root_outline(C_BLOB *blob) {
  C_OUTLINE_IT it(blob->out_list());
  if (it.empty()) {
    throw std::runtime_error("synthetic fixed-chop blob has no outer outline");
  }
  C_OUTLINE *outline = it.extract();
  it.forward();
  return outline;
}

uint64_t outline_step_hash(C_OUTLINE *outline) {
  uint64_t hash = 14695981039346656037ULL;
  for (int step = 0; step < outline->pathlength(); ++step) {
    hash ^= static_cast<uint8_t>(outline->chain_code(step));
    hash *= 1099511628211ULL;
  }
  return hash;
}

int outline_child_count(C_OUTLINE *outline) {
  C_OUTLINE_IT it(outline->child());
  int count = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++count;
  }
  return count;
}

void append_outline_summary(std::ostream &out, const std::string &path, int depth,
                            C_OUTLINE *outline) {
  const TBOX box = outline->bounding_box();
  C_OUTLINE_IT child_it(outline->child());
  const int children = outline_child_count(outline);
  out << "O " << path << ' ' << depth << ' ' << outline->start_pos().x() << ','
      << outline->start_pos().y() << ' ' << outline->pathlength() << ' '
      << hex64(outline_step_hash(outline)) << ' ' << box_text(box) << ' '
      << (outline->flag(COUT_INVERSE) ? 1 : 0) << ' ' << children << '\n';
  int child_index = 0;
  for (child_it.mark_cycle_pt(); !child_it.cycled_list(); child_it.forward()) {
    append_outline_summary(out, path + "." + std::to_string(child_index++), depth + 1,
                           child_it.data());
  }
}

void dump_outline_list(std::ostream &out, const std::string &label, C_OUTLINE_LIST *list) {
  out << "OUTS " << label << ' ' << list->length() << '\n';
  C_OUTLINE_IT it(list);
  int index = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    append_outline_summary(out, label + "/" + std::to_string(index++), 0, it.data());
  }
}

void clear_outline_list(C_OUTLINE_LIST *list) {
  C_OUTLINE_IT it(list);
  while (!it.empty()) {
    C_OUTLINE *outline = it.extract();
    it.forward();
    clear_outline_list(outline->child());
    delete outline;
  }
}

std::vector<std::pair<char, C_OUTLINE_FRAG *>> collect_fragments(C_OUTLINE_FRAG_LIST *list,
                                                                 char side) {
  std::vector<std::pair<char, C_OUTLINE_FRAG *>> result;
  C_OUTLINE_FRAG_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    result.emplace_back(side, it.data());
  }
  return result;
}

void append_fragment_list(std::ostream &out, C_OUTLINE_FRAG_LIST *list, char side,
                          const std::unordered_map<C_OUTLINE_FRAG *, int> &ids) {
  out << "FRAGS " << side << ' ' << list->length() << '\n';
  C_OUTLINE_FRAG_IT it(list);
  int index = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    C_OUTLINE_FRAG *frag = it.data();
    int other = -1;
    const auto found = ids.find(frag->other_end);
    if (found != ids.end()) {
      other = found->second;
    }
    out << "F " << side << ' ' << index++ << ' ' << other << ' ' << frag->ycoord << ' '
        << frag->start.x() << ',' << frag->start.y() << ' ' << frag->end.x() << ','
        << frag->end.y() << ' ' << (frag->steps != nullptr ? 1 : 0) << ' ' << frag->stepcount << ' ';
    for (int step = 0; step < frag->stepcount; ++step) {
      char bits[4];
      std::snprintf(bits, sizeof(bits), "%02x",
                    static_cast<unsigned int>(static_cast<uint8_t>(frag->steps[step].get_dir())));
      out << bits;
    }
    out << '\n';
    if (frag->steps != nullptr) {
      C_OUTLINE *closed = frag->close();
      if (closed != nullptr) {
        append_outline_summary(out, "FC" + std::string(1, side) + "/" + std::to_string(index - 1),
                               0, closed);
        delete closed;
      }
    }
  }
}

void dump_fragment_pair(std::ostream &out, C_OUTLINE_FRAG_LIST *left,
                        C_OUTLINE_FRAG_LIST *right) {
  std::vector<std::pair<char, C_OUTLINE_FRAG *>> all = collect_fragments(left, 'L');
  std::vector<std::pair<char, C_OUTLINE_FRAG *>> right_fragments = collect_fragments(right, 'R');
  all.insert(all.end(), right_fragments.begin(), right_fragments.end());
  std::unordered_map<C_OUTLINE_FRAG *, int> ids;
  for (size_t index = 0; index < all.size(); ++index) {
    ids.emplace(all[index].second, static_cast<int>(index));
  }
  append_fragment_list(out, left, 'L', ids);
  append_fragment_list(out, right, 'R', ids);
}

void clear_fragment_list(C_OUTLINE_FRAG_LIST *list) {
  C_OUTLINE_FRAG_IT it(list);
  while (!it.empty()) {
    C_OUTLINE_FRAG *frag = it.extract();
    it.forward();
    delete frag;
  }
}

std::string chop_case_name(const ChopShape &shape, const ChopBoundary &boundary) {
  return shape.name + "." + boundary.name;
}

int chop_coordinate(const ChopBoundary &boundary) {
  return 2 + boundary.offset;
}

void run_fixed_chop_coutline_case(std::ostream &out, const ChopShape &shape,
                                  const ChopBoundary &boundary) {
  trace_fpchop("CHOP " + chop_case_name(shape, boundary));
  C_BLOB *blob = chop_blob(shape);
  C_OUTLINE_IT source_it(blob->out_list());
  C_OUTLINE *source = source_it.data();
  C_OUTLINE_FRAG_LIST left;
  C_OUTLINE_FRAG_LIST right;
  const bool chopped = fixed_chop_coutline(source, static_cast<int16_t>(chop_coordinate(boundary)),
                                           boundary.pitch_error, &left, &right);
  out << "CHOP " << chop_case_name(shape, boundary) << ' ' << chop_coordinate(boundary) << ' '
      << hex32(fbits(boundary.pitch_error)) << ' ' << (chopped ? 1 : 0) << '\n';
  dump_fragment_pair(out, &left, &right);
  clear_fragment_list(&left);
  clear_fragment_list(&right);
  clear_outline_list(blob->out_list());
  delete blob;
}

void run_fixed_split_coutline_case(std::ostream &out, const ChopShape &shape,
                                   const ChopBoundary &boundary) {
  trace_fpchop("SPLIT " + chop_case_name(shape, boundary));
  C_BLOB *blob = chop_blob(shape);
  C_OUTLINE *source = extract_root_outline(blob);
  C_OUTLINE_LIST left;
  C_OUTLINE_LIST right;
  C_OUTLINE_IT left_it(&left);
  C_OUTLINE_IT right_it(&right);
  fixed_split_coutline(source, static_cast<int16_t>(chop_coordinate(boundary)),
                       boundary.pitch_error, &left_it, &right_it);
  out << "SPLIT " << chop_case_name(shape, boundary) << ' ' << chop_coordinate(boundary) << ' '
      << hex32(fbits(boundary.pitch_error)) << '\n';
  dump_outline_list(out, "L", &left);
  dump_outline_list(out, "R", &right);
  delete blob;
  clear_outline_list(&left);
  clear_outline_list(&right);
}

void run_fixed_chop_cblob_case(std::ostream &out, const ChopShape &shape,
                               const ChopBoundary &boundary) {
  trace_fpchop("CBLOB " + chop_case_name(shape, boundary));
  C_BLOB *blob = chop_blob(shape);
  C_OUTLINE_LIST left;
  C_OUTLINE_LIST right;
  fixed_chop_cblob(blob, static_cast<int16_t>(chop_coordinate(boundary)), boundary.pitch_error,
                   &left, &right);
  out << "CBLOB " << chop_case_name(shape, boundary) << ' ' << chop_coordinate(boundary) << ' '
      << hex32(fbits(boundary.pitch_error)) << '\n';
  dump_outline_list(out, "L", &left);
  dump_outline_list(out, "R", &right);
  clear_outline_list(&left);
  clear_outline_list(&right);
}

void run_split_to_blob_case(std::ostream &out, const ChopShape &shape,
                            const ChopBoundary &boundary) {
  trace_fpchop("SPLIT_TO_BLOB " + chop_case_name(shape, boundary));
  C_OUTLINE_LIST left;
  C_OUTLINE_LIST right;
  split_to_blob(new BLOBNBOX(chop_blob(shape)), static_cast<int16_t>(chop_coordinate(boundary)),
                boundary.pitch_error, &left, &right);
  out << "SPLIT_TO_BLOB " << chop_case_name(shape, boundary) << ' ' << chop_coordinate(boundary)
      << ' ' << hex32(fbits(boundary.pitch_error)) << '\n';
  dump_outline_list(out, "L", &left);
  dump_outline_list(out, "R", &right);
  clear_outline_list(&left);
  clear_outline_list(&right);
}

void run_carryover_cases(std::ostream &out) {
  for (const ChopShape &shape : chop_shapes()) {
    for (const ChopBoundary &boundary : chop_boundaries()) {
      if (boundary.name != "left_plus_pitch_error2" && boundary.name != "middle_error0") {
        continue;
      }
      {
        C_OUTLINE_LIST left;
        C_OUTLINE_LIST right;
        C_OUTLINE_IT right_it(&right);
        C_BLOB *seed = chop_blob(shape);
        right_it.add_to_end(extract_root_outline(seed));
        delete seed;
        fixed_chop_cblob(nullptr, static_cast<int16_t>(chop_coordinate(boundary)),
                         boundary.pitch_error, &left, &right);
        out << "CBLOB_CARRY " << chop_case_name(shape, boundary) << ' '
            << chop_coordinate(boundary) << ' ' << hex32(fbits(boundary.pitch_error)) << '\n';
        dump_outline_list(out, "L", &left);
        dump_outline_list(out, "R", &right);
        clear_outline_list(&left);
        clear_outline_list(&right);
      }
      {
        C_OUTLINE_LIST left;
        C_OUTLINE_LIST right;
        C_OUTLINE_IT right_it(&right);
        C_BLOB *seed = chop_blob(shape);
        right_it.add_to_end(extract_root_outline(seed));
        delete seed;
        split_to_blob(nullptr, static_cast<int16_t>(chop_coordinate(boundary)),
                      boundary.pitch_error, &left, &right);
        out << "SPLIT_TO_BLOB_CARRY " << chop_case_name(shape, boundary) << ' '
            << chop_coordinate(boundary) << ' ' << hex32(fbits(boundary.pitch_error)) << '\n';
        dump_outline_list(out, "L", &left);
        dump_outline_list(out, "R", &right);
        clear_outline_list(&left);
        clear_outline_list(&right);
      }
    }
  }
}

std::vector<std::string> werddump_flags(WERD *word) {
  std::string flags;
  for (int flag = 0; flag <= static_cast<int>(W_INVERSE); ++flag) {
    flags.push_back(word->flag(static_cast<WERD_FLAGS>(flag)) ? '1' : '0');
  }
  return {flags};
}

void dump_touching_row(std::ostream &out, const std::string &name, TO_ROW *to_row, ROW *row) {
  std::vector<WERD *> words;
  WERD_IT word_it(row->word_list());
  for (word_it.mark_cycle_pt(); !word_it.cycled_list(); word_it.forward()) {
    words.push_back(word_it.data());
  }
  out << "MONO " << name << ' ' << hex32(fbits(to_row->fixed_pitch)) << " cells=2,6,10,14 words="
      << words.size() << '\n';
  int total_blobs = 0;
  int total_outlines = 0;
  for (size_t word_index = 0; word_index < words.size(); ++word_index) {
    WERD *word = words[word_index];
    C_BLOB_IT blob_it(word->cblob_list());
    out << "WORD " << name << ' ' << word_index << ' ' << static_cast<int>(word->space()) << ' '
        << werddump_flags(word).front() << ' ' << box_text(word->bounding_box()) << ' '
        << word->cblob_list()->length() << ' ' << word->rej_cblob_list()->length() << '\n';
    int blob_index = 0;
    for (blob_it.mark_cycle_pt(); !blob_it.cycled_list(); blob_it.forward()) {
      C_BLOB *blob = blob_it.data();
      out << "MBLOB " << name << ' ' << word_index << ' ' << blob_index << ' '
          << box_text(blob->bounding_box()) << '\n';
      dump_outline_list(out, "M" + name + "/" + std::to_string(word_index) + "/" +
                                std::to_string(blob_index),
                        blob->out_list());
      total_outlines += blob->out_list()->length();
      ++blob_index;
      ++total_blobs;
    }
  }
  out << "MONO_END " << name << ' ' << total_blobs << ' ' << total_outlines << '\n';
}

void run_touching_rows(std::ostream &out) {
  const std::vector<ChopShape> rows = {
      {"touching_rect", {{{2, 0}, {14, 0}, {14, 8}, {2, 8}}}},
      {"touching_runs", {{{2, 0}, {14, 0}, {14, 2}, {8, 2}, {8, 4}, {14, 4}, {14, 6}, {2, 6}}}},
  };
  for (const ChopShape &shape : rows) {
    trace_fpchop("MONO " + shape.name);
    TO_ROW to_row;
    to_row.fixed_pitch = 4.0f;
    to_row.baseline = constant_baseline(0, 16, 0.0);
    BLOBNBOX_IT blob_it(to_row.blob_list());
    blob_it.add_to_end(new BLOBNBOX(chop_blob(shape)));
    ICOORDELT_IT cell_it(&to_row.char_cells);
    for (int x : {2, 6, 10, 14}) {
      cell_it.add_to_end(new ICOORDELT(static_cast<int16_t>(x), 0));
    }
    trace_fpchop("MONO calling fixed_pitch_words " + shape.name);
    ROW *row = fixed_pitch_words(&to_row);
    trace_fpchop("MONO fixed_pitch_words returned " + shape.name);
    if (row == nullptr) {
      throw std::runtime_error("fixed_pitch_words returned no row for " + shape.name);
    }
    dump_touching_row(out, shape.name, &to_row, row);
    trace_fpchop("MONO dumped " + shape.name);
    delete row;
  }
}

void run_fpchop_cases(std::ostream &out) {
  trace_fpchop("BEGIN");
  out << "DIRECT 1\n";
  for (const ChopShape &shape : chop_shapes()) {
    for (const ChopBoundary &boundary : chop_boundaries()) {
      run_fixed_chop_coutline_case(out, shape, boundary);
      run_fixed_split_coutline_case(out, shape, boundary);
      run_fixed_chop_cblob_case(out, shape, boundary);
      run_split_to_blob_case(out, shape, boundary);
    }
  }
  run_carryover_cases(out);
  run_touching_rows(out);
  out << "END\n";
}
