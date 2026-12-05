#!/usr/bin/env python3
"""Require the geometry oracle and its focused regression in the kernels results."""
import sys
import xml.etree.ElementTree as ET


# geometry/harness.cpp: the native comparison and the scenario 31 regression.
# geometry/atan2f.cpp: the dense comparison against glibc 2.39.
def main():
    root = ET.parse(sys.argv[1]).getroot()
    required = (
        "GeometryReferenceTests.NativeGeometry",
        "GlibcMathTests.Atan2fDenseReference",
        "RectTests.MajorOverlapWithWrappedHeight",
    )
    results = [element for element in root.iter() if element.tag.endswith("}UnitTestResult")]
    for name in required:
        matching = [result for result in results if name in result.get("testName", "")]
        if len(matching) != 1 or matching[0].get("outcome") != "Passed":
            raise SystemExit(f"Required geometry test did not pass exactly once: {name}")
        print(f"Verified kernels test: {name}")


if __name__ == "__main__":
    main()
