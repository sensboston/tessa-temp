// Differential reference for the upstream list templates in Tesseract 5.5.5.
#include "lsterr.h"
#include "serialis.h"
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <fstream>
#include <iostream>
#include <unordered_map>
#include <type_traits>
#include <vector>

// Expose fields for snapshots without changing the upstream list algorithms.
#define private public
#define class struct
#include "elst.h"
#include "elst2.h"
#include "clst.h"
#undef class
#undef private

struct ForwardItem : tesseract::IntrusiveForwardList<ForwardItem>::Link {
  explicit ForwardItem(int value) : id(value) {}
  int id;
};
struct DoublyItem : tesseract::IntrusiveList<DoublyItem>::Link {
  explicit DoublyItem(int value) : id(value) {}
  int id;
};
struct ConsItem {
  explicit ConsItem(int value) : id(value) {}
  int id;
};

static std::uint32_t random_next(std::uint64_t &state) {
  state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
  return static_cast<std::uint32_t>(state >> 33);
}

template<typename Item> struct Traits;
template<> struct Traits<ForwardItem> {
  using List = tesseract::IntrusiveForwardList<ForwardItem>;
  using Link = ForwardItem;
  static int id(Link *link) { return link->id; }
  static constexpr bool cons = false;
};
template<> struct Traits<DoublyItem> {
  using List = tesseract::IntrusiveList<DoublyItem>;
  using Link = DoublyItem;
  static int id(Link *link) { return link->id; }
  static constexpr bool cons = false;
};
template<> struct Traits<ConsItem> {
  using List = tesseract::ConsList<ConsItem>;
  using Link = List::Link;
  static int id(Link *link) { return link->data->id; }
  static constexpr bool cons = true;
};

template<typename Item>
static int compare_item(const Item *a, const Item *b) {
  int left = a->id % 5;
  int right = b->id % 5;
  return (left > right) - (left < right);
}

template<typename Item>
static void run_scenario(std::ostream &out, int scenario) {
  using Trait = Traits<Item>;
  using List = typename Trait::List;
  using Link = typename Trait::Link;
  using Iterator = typename List::Iterator;
  std::unordered_map<Link *, int> ids;
  std::vector<Item *> detached;
  std::vector<Item *> cons_items;
  bool need_reset = false;
  bool empty_ready = true;
  std::uint64_t state = static_cast<std::uint64_t>(scenario) + 1;
  int operations = 50 + static_cast<int>(random_next(state) % 151);
  {
    List list;
    Iterator it(&list);
    for (int step = 0; step < operations; ++step) {
      auto choice = random_next(state) % 20;
      if (need_reset) {
        choice = 20;
        need_reset = false;
      } else if (list.empty()) {
        if (empty_ready) {
          choice %= 4;
        } else {
          choice = 20;
        }
      } else if (it.current_extracted()) {
        choice %= 5;
        if (it.ex_current_was_cycle_pt && (choice == 2 || choice == 3)) {
          choice = 4;
        }
      }
      if (choice == 13 && it.cycle_pt != nullptr) {
        choice = 4;
      }
      if constexpr (!std::is_same_v<Item, DoublyItem>) {
        if (choice == 14) {
          choice = 4;
        }
      }
      if (choice == 18 || choice == 19) {
        Link *link = list.last->next;
        while (link != list.last) {
          if (Trait::id(link) % 5 > Trait::id(link->next) % 5) {
            choice = 4;
            break;
          }
          link = link->next;
        }
      }
      if (choice == 19 && !std::is_same_v<Item, ForwardItem>) {
        choice = 18;
      }
      int result = -1;
      if (choice < 4) {
        auto *item = new Item(step + 1);
        if constexpr (Trait::cons) {
          cons_items.push_back(item);
        }
        switch (choice) {
          case 0:
            it.add_after_then_move(item);
            break;
          case 1:
            it.add_before_then_move(item);
            break;
          case 2:
            it.add_after_stay_put(item);
            break;
          default:
            it.add_before_stay_put(item);
            break;
        }
      } else if (choice == 4) {
        Item *item = it.forward();
        result = item != nullptr ? item->id : -1;
      } else if (choice == 5) {
        auto *item = it.extract();
        result = item->id;
        if constexpr (!Trait::cons) {
          detached.push_back(item);
        }
      } else if (choice == 6) {
        Item *item = it.move_to_first();
        result = item != nullptr ? item->id : -1;
      } else if (choice == 7) {
        Item *item = it.move_to_last();
        result = item != nullptr ? item->id : -1;
      } else if (choice == 8) {
        it.mark_cycle_pt();
      } else if (choice >= 9 && choice <= 12) {
        result = it.data_relative(static_cast<int>(choice) - 10)->id;
      } else if (choice == 13) {
        it.sort(compare_item<Item>);
      } else if (choice == 14) {
        if constexpr (std::is_same_v<Item, DoublyItem>) {
          Item *item = it.backward();
          result = item != nullptr ? item->id : -1;
        }
      } else if (choice == 15) {
        auto *item = new Item(step + 1);
        if constexpr (Trait::cons) {
          cons_items.push_back(item);
        }
        it.add_to_end(item);
      } else if (choice == 16) {
        Iterator copy(it);
        it = copy;
      } else if (choice == 17) {
        if constexpr (Trait::cons) {
          list.shallow_clear();
        } else {
          list.clear();
        }
      } else if (choice == 18 || choice == 19) {
        auto *item = new Item(step + 1);
        bool unique = (step % 2) == 0;
        if constexpr (Trait::cons) {
          cons_items.push_back(item);
          result = list.add_sorted(compare_item<Item>, unique, item) ? 1 : 0;
        } else if constexpr (std::is_same_v<Item, ForwardItem>) {
          if (choice == 19) {
            Item *found = list.add_sorted_and_find(compare_item<Item>, unique, item);
            result = found->id;
            if (found != item) {
              delete item;
            }
          } else {
            bool added = list.add_sorted(compare_item<Item>, unique, item);
            result = added ? 1 : 0;
            if (!added) {
              delete item;
            }
          }
        } else {
          list.add_sorted(compare_item<Item>, item);
          result = 1;
        }
        need_reset = true;
      } else {
        it.set_to_list(&list);
        empty_ready = true;
      }
      if ((choice == 5 || choice == 17) && list.empty()) {
        empty_ready = false;
      }
      out << scenario << ' ' << step << ' ' << choice << ' ';
      if (list.last != nullptr) {
        Link *link = list.last->next;
        do {
          ids[link] = Trait::id(link);
          out << Trait::id(link) << ',';
          link = link->next;
        } while (link != list.last->next);
      }
      auto emit = [&](Link *link) {
        if (link == nullptr) {
          out << '-';
        } else {
          auto found = ids.find(link);
          if (found == ids.end()) {
            std::cerr << "Unknown iterator link\n";
            std::exit(2);
          }
          out << found->second;
        }
      };
      out << '|';
      emit(it.prev);
      out << ',';
      emit(it.current);
      out << ',';
      emit(it.next);
      out << ',';
      emit(it.cycle_pt);
      out << '|' << it.ex_current_was_last << it.ex_current_was_cycle_pt << it.started_cycling;
      out << '|' << it.at_first() << it.at_last() << it.cycled_list() << it.current_extracted() << '|';
      if (result < 0) {
        out << '-';
      } else {
        out << result;
      }
      out << '\n';
    }
  }
  for (auto *item : detached) {
    delete item;
  }
  for (auto *item : cons_items) {
    delete item;
  }
}

template<typename Item>
static Item *copy_item(const Item *item) {
  return new Item(item->id + 10000);
}

// Directed multi-list scenarios. Each step is followed by a snapshot of all lists and iterators.
template<typename Item>
static void run_multi(std::ostream &out, int scenario) {
  using Trait = Traits<Item>;
  using List = typename Trait::List;
  using Link = typename Trait::Link;
  using Iterator = typename List::Iterator;
  std::vector<Item *> cons_items;
  std::vector<Item *> detached;
  std::unordered_map<Link *, int> ids;
  std::uint64_t state = static_cast<std::uint64_t>(scenario) + 5001;
  int base = static_cast<int>(random_next(state) % 100) * 100;
  int sizes[3];
  for (int i = 0; i < 3; ++i) {
    sizes[i] = 2 + static_cast<int>(random_next(state) % 3);
  }
  if (scenario % 4 == 0) {
    sizes[2] = 0;
  }
  {
    List lists[3];
    Iterator first(&lists[0]);
    Iterator second(&lists[1]);
    Iterator third(&lists[2]);
    Iterator *its[] = {&first, &second, &third};
    int step = 0;
    auto snapshot = [&](const char *operation) {
      out << "multi " << scenario << ' ' << step++ << ' ' << operation;
      for (auto &list : lists) {
        out << '|';
        if (!list.empty()) {
          Link *link = list.last->next;
          do {
            ids[link] = Trait::id(link);
            out << Trait::id(link) << ',';
            link = link->next;
          } while (link != list.last->next);
        }
      }
      auto emit = [&](Link *link) {
        if (link == nullptr) {
          out << '-';
        } else {
          auto found = ids.find(link);
          if (found == ids.end()) {
            std::cerr << "Unknown multi-list iterator link\n";
            std::exit(2);
          }
          out << found->second;
        }
      };
      for (auto *it : its) {
        out << '|';
        emit(it->prev);
        out << ',';
        emit(it->current);
        out << ',';
        emit(it->next);
        out << ',';
        emit(it->cycle_pt);
        out << ':' << it->ex_current_was_last << it->ex_current_was_cycle_pt << it->started_cycling;
        out << ':' << it->at_first() << it->at_last() << it->cycled_list() << it->current_extracted();
      }
      out << '\n';
    };
    for (int list = 0; list < 3; ++list) {
      for (int i = 0; i < sizes[list]; ++i) {
        auto *item = new Item(base + list * 10 + i + 1);
        if constexpr (Trait::cons) {
          cons_items.push_back(item);
        }
        its[list]->add_to_end(item);
        snapshot("add");
      }
    }
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second.set_to_list(&lists[1]);
    snapshot("reset1");
    third.set_to_list(&lists[2]);
    snapshot("reset2");
    first.move_to_last();
    snapshot("last0");
    first.exchange(&second);
    snapshot("exchange_cross");
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second.set_to_list(&lists[0]);
    snapshot("reset1");
    second.move_to_last();
    snapshot("last1");
    first.exchange(&second);
    snapshot("exchange_ends");
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second.set_to_list(&lists[0]);
    snapshot("reset1");
    second.forward();
    snapshot("forward1");
    first.exchange(&second);
    snapshot("exchange_adjacent");
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second.set_to_list(&lists[0]);
    snapshot("reset1");
    if (scenario % 5 == 0 && sizes[0] + sizes[1] + sizes[2] >= 5) {
      if (scenario % 2 == 0) {
        first.move_to_last();
        snapshot("last0");
      }
      Item *item = first.extract();
      if constexpr (!Trait::cons) {
        detached.push_back(item);
      }
      snapshot("extract0");
    }
    first.add_list_before(&lists[2]);
    snapshot("before2");
    third.set_to_list(&lists[2]);
    snapshot("reset2");
    first.add_list_after(&lists[1]);
    snapshot("after1");
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second = first;
    snapshot("copy0to1");
    second.forward();
    snapshot("forward1");
    second.forward();
    snapshot("forward1");
    first.exchange(&second);
    snapshot("exchange_nonadjacent");
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    first.mark_cycle_pt();
    snapshot("mark0");
    while (!first.cycled_list()) {
      first.forward();
      snapshot("forward0");
    }
    for (int i = 0; i < 12; ++i) {
      first.forward();
      snapshot("forward0");
    }
    first.set_to_list(&lists[0]);
    snapshot("reset0");
    second.set_to_list(&lists[0]);
    snapshot("reset1");
    second.move_to_last();
    snapshot("last1");
    if constexpr (!std::is_same_v<Item, DoublyItem>) {
      first.mark_cycle_pt();
      snapshot("mark0");
      second.mark_cycle_pt();
      snapshot("mark1");
      lists[1].assign_to_sublist(&first, &second);
      snapshot("sublist");
      first.set_to_list(&lists[0]);
      snapshot("reset0");
      second.set_to_list(&lists[0]);
      snapshot("reset1");
      first.add_list_after(&lists[1]);
      snapshot("after_empty0");
      second.set_to_list(&lists[1]);
      snapshot("reset1_1");
      second.add_list_before(&lists[0]);
      snapshot("before_empty1");
      first.set_to_list(&lists[0]);
      snapshot("reset0");
      second.set_to_list(&lists[0]);
      snapshot("reset1");
    } else {
      third.add_list_after(&lists[0]);
      snapshot("after_empty2");
      second.set_to_list(&lists[0]);
      snapshot("reset1");
      second.add_list_before(&lists[2]);
      snapshot("before_empty0");
      first.set_to_list(&lists[0]);
      snapshot("reset0");
      second.set_to_list(&lists[0]);
      snapshot("reset1");
      third.set_to_list(&lists[2]);
      snapshot("reset2");
    }
    if constexpr (Trait::cons) {
      lists[1].sort(compare_item<Item>);
      snapshot("sort_source");
      lists[0].set_subtract(compare_item<Item>, true, &lists[1], &lists[2]);
      snapshot("subtract");
    } else if constexpr (std::is_same_v<Item, DoublyItem>) {
      lists[1].deep_copy(&lists[0], copy_item<Item>);
      snapshot("deep");
    } else {
      lists[0].deep_copy(&lists[1], copy_item<Item>);
      snapshot("deep");
    }
    if constexpr (!std::is_same_v<Item, DoublyItem>) {
      first.set_to_list(&lists[0]);
      snapshot("reset0");
      second.set_to_list(&lists[0]);
      snapshot("reset1");
      if (scenario % 2 == 0) {
        first.move_to_last();
        snapshot("last0");
        second.forward();
        snapshot("forward1");
      } else {
        first.forward();
        snapshot("forward0");
        for (int i = 0; i < 3; ++i) {
          second.forward();
          snapshot("forward1");
        }
      }
      first.mark_cycle_pt();
      snapshot("mark0");
      second.mark_cycle_pt();
      snapshot("mark1");
      lists[2].assign_to_sublist(&first, &second);
      snapshot("partial_sublist");
      if constexpr (Trait::cons) {
        lists[2].shallow_clear();
      } else {
        lists[2].clear();
      }
      snapshot("clear2");
    }
    if constexpr (Trait::cons) {
      first.set_to_list(&lists[1]);
      snapshot("reset0_1");
      second.set_to_list(&lists[1]);
      snapshot("reset1_1");
      Item *existing = lists[1].last->next->data;
      lists[2].add_sorted(compare_item<Item>, false, existing);
      snapshot("same_data_first");
      lists[0].set_subtract(compare_item<Item>, true, &lists[1], &lists[2]);
      snapshot("subtract_some");
      lists[2].add_sorted(compare_item<Item>, false, existing);
      snapshot("same_data_second");
      lists[2].shallow_clear();
      snapshot("clear2");
    }
    lists[2].shallow_copy(&lists[1]);
    snapshot("shallow");
    if constexpr (Trait::cons) {
      Item *existing = lists[1].last->next->data;
      bool added = lists[1].add_sorted(compare_item<Item>, true, existing);
      snapshot(added ? "duplicate_added" : "duplicate_rejected");
      lists[0].set_subtract(compare_item<Item>, false, &lists[1], &lists[2]);
      snapshot("subtract_all");
    }
    // Avoid destroying the aliased nodes twice; shallow_copy shares the ring.
    lists[2].last = nullptr;
  }
  for (auto *item : detached) {
    delete item;
  }
  for (auto *item : cons_items) {
    delete item;
  }
}

// Explicit empty, singleton and two-element extraction cycles.
template<typename Item>
static void run_edge(std::ostream &out, int scenario, int size) {
  using Trait = Traits<Item>;
  using List = typename Trait::List;
  using Link = typename Trait::Link;
  std::vector<Item *> detached;
  std::vector<Item *> cons_items;
  std::unordered_map<Link *, int> ids;
  {
    List list;
    typename List::Iterator it(&list);
    int step = 0;
    auto snapshot = [&](int choice) {
      out << scenario << ' ' << step++ << ' ' << choice << ' ';
      if (!list.empty()) {
        Link *link = list.last->next;
        do {
          ids[link] = Trait::id(link);
          out << Trait::id(link) << ',';
          link = link->next;
        } while (link != list.last->next);
      }
      auto emit = [&](Link *link) {
        if (link == nullptr) {
          out << '-';
        } else {
          auto found = ids.find(link);
          if (found == ids.end()) {
            std::cerr << "Unknown edge iterator link\n";
            std::exit(2);
          }
          out << found->second;
        }
      };
      out << '|';
      emit(it.prev);
      out << ',';
      emit(it.current);
      out << ',';
      emit(it.next);
      out << ',';
      emit(it.cycle_pt);
      out << '|' << it.ex_current_was_last << it.ex_current_was_cycle_pt << it.started_cycling;
      out << '|' << it.at_first() << it.at_last() << it.cycled_list() << it.current_extracted();
      out << "|-\n";
    };
    for (int i = 0; i < size; ++i) {
      auto *item = new Item(i + 1);
      if constexpr (Trait::cons) {
        cons_items.push_back(item);
      }
      it.add_to_end(item);
      snapshot(15);
    }
    it.move_to_first();
    snapshot(6);
    it.mark_cycle_pt();
    snapshot(8);
    while (!list.empty()) {
      Item *item = it.extract();
      if constexpr (!Trait::cons) {
        detached.push_back(item);
      }
      snapshot(5);
      it.forward();
      snapshot(4);
    }
  }
  for (auto *item : detached) {
    delete item;
  }
  for (auto *item : cons_items) {
    delete item;
  }
}

int main(int argc, char **argv) {
  if (argc != 2) {
    std::cerr << "Usage: harness output-file\n";
    return 2;
  }
  std::ofstream out(argv[1]);
  if (!out) {
    return 2;
  }
  for (int scenario = 0; scenario < 3000; ++scenario) {
    if (scenario % 3 == 0) {
      run_scenario<ForwardItem>(out, scenario);
    } else if (scenario % 3 == 1) {
      run_scenario<DoublyItem>(out, scenario);
    } else {
      run_scenario<ConsItem>(out, scenario);
    }
  }
  for (int size = 0; size < 3; ++size) {
    run_edge<ForwardItem>(out, 3000 + size, size);
    run_edge<DoublyItem>(out, 3003 + size, size);
    run_edge<ConsItem>(out, 3006 + size, size);
  }
  for (int scenario = 0; scenario < 3000; ++scenario) {
    if (scenario % 3 == 0) {
      run_multi<ForwardItem>(out, scenario);
    } else if (scenario % 3 == 1) {
      run_multi<DoublyItem>(out, scenario);
    } else {
      run_multi<ConsItem>(out, scenario);
    }
  }
  return out ? 0 : 2;
}
