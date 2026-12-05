// Preliminary native API smoke test. This is not the differential harness.
// Build against the ccutil directory from Tesseract 5.5.5 with -DNDEBUG.
#include "elst.h"
#include "elst2.h"
#include "clst.h"

#include <iostream>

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

template <typename List, typename Item>
bool exercise(const char *name) {
  List list;
  typename List::Iterator it(&list);
  it.add_to_end(new Item(1));
  it.add_to_end(new Item(2));
  it.move_to_first();
  if (it.data()->id != 1 || it.forward()->id != 2) {
    std::cerr << name << ": unexpected order\n";
    return false;
  }
  Item *extracted = it.extract();
  if (extracted->id != 2) {
    delete extracted;
    std::cerr << name << ": unexpected extraction\n";
    return false;
  }
  delete extracted;
  it.move_to_first();
  delete it.extract();
  if (!list.empty()) {
    std::cerr << name << ": list is not empty\n";
    return false;
  }
  std::cout << name << ": ok\n";
  return true;
}

int main() {
  bool forward = exercise<tesseract::IntrusiveForwardList<ForwardItem>, ForwardItem>("elst");
  bool doubly = exercise<tesseract::IntrusiveList<DoublyItem>, DoublyItem>("elst2");
  bool cons = exercise<tesseract::ConsList<ConsItem>, ConsItem>("clst");
  return forward && doubly && cons ? 0 : 1;
}
