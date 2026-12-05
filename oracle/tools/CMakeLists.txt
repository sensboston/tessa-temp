# tessdump: the native dump tool of the oracle. See docs/DUMPS.md.
#
# This is an own CMake project, not part of the upstream Tesseract build: it
# links the static libtesseract.a of the same build (tesseract-static-build in
# oracle/build.sh), so it can read the internal classes the dump points use
# (TessdataManager, LSTMRecognizer, UNICHARSET, UnicharCompress) and calls the
# dump code of oracle/patches/0001-tess-dump.patch, not a copy of it.
cmake_minimum_required(VERSION 3.16)
project(tessdump LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# TESSERACT_SOURCE_DIR: the patched Tesseract source tree.
# TESSERACT_STATIC_LIB: libtesseract.a built from it.
# TESSERACT_BUILD_DIR:  the build directory of that static library (config_auto.h).
# LEPTONICA_INCLUDE_DIR / LEPTONICA_LIBRARY: the Leptonica install.
if(NOT TESSERACT_SOURCE_DIR OR NOT TESSERACT_STATIC_LIB OR NOT TESSERACT_BUILD_DIR)
  message(FATAL_ERROR "TESSERACT_SOURCE_DIR, TESSERACT_STATIC_LIB and TESSERACT_BUILD_DIR are required")
endif()

# Fail with a clear message when a path is wrong. A relative include directory
# would otherwise be resolved against this project's source directory and the
# build would stop with a "header not found" that hides the real mistake.
get_filename_component(TESSERACT_SOURCE_DIR "${TESSERACT_SOURCE_DIR}" ABSOLUTE)
get_filename_component(TESSERACT_STATIC_LIB "${TESSERACT_STATIC_LIB}" ABSOLUTE)
get_filename_component(TESSERACT_BUILD_DIR "${TESSERACT_BUILD_DIR}" ABSOLUTE)
foreach(required
    "${TESSERACT_SOURCE_DIR}/src/lstm/lstmrecognizer.h"
    "${TESSERACT_SOURCE_DIR}/src/ccutil/tessdump.h"
    "${TESSERACT_BUILD_DIR}/config_auto.h"
    "${TESSERACT_STATIC_LIB}")
  if(NOT EXISTS "${required}")
    message(FATAL_ERROR "missing ${required}; check TESSERACT_SOURCE_DIR, TESSERACT_BUILD_DIR and TESSERACT_STATIC_LIB")
  endif()
endforeach()

if(NOT LEPTONICA_INCLUDE_DIR OR NOT EXISTS "${LEPTONICA_INCLUDE_DIR}/allheaders.h")
  message(FATAL_ERROR "LEPTONICA_INCLUDE_DIR must contain allheaders.h, got '${LEPTONICA_INCLUDE_DIR}'")
endif()
if(NOT LEPTONICA_LIBRARY OR NOT EXISTS "${LEPTONICA_LIBRARY}")
  message(FATAL_ERROR "LEPTONICA_LIBRARY does not exist: '${LEPTONICA_LIBRARY}'")
endif()

add_executable(tessdump tessdump.cpp)
target_include_directories(tessdump PRIVATE
  "${TESSERACT_SOURCE_DIR}/include"
  "${TESSERACT_SOURCE_DIR}/src"
  "${TESSERACT_SOURCE_DIR}/src/arch"
  "${TESSERACT_SOURCE_DIR}/src/ccmain"
  "${TESSERACT_SOURCE_DIR}/src/ccstruct"
  "${TESSERACT_SOURCE_DIR}/src/ccutil"
  "${TESSERACT_SOURCE_DIR}/src/classify"
  "${TESSERACT_SOURCE_DIR}/src/cutil"
  "${TESSERACT_SOURCE_DIR}/src/dict"
  "${TESSERACT_SOURCE_DIR}/src/lstm"
  "${TESSERACT_SOURCE_DIR}/src/textord"
  "${TESSERACT_SOURCE_DIR}/src/wordrec"
  "${TESSERACT_SOURCE_DIR}/src/viewer"
  "${TESSERACT_BUILD_DIR}"
  "${TESSERACT_BUILD_DIR}/include"
  "${LEPTONICA_INCLUDE_DIR}")
target_compile_definitions(tessdump PRIVATE HAVE_CONFIG_H)
target_compile_options(tessdump PRIVATE -ffp-contract=off)

# Whole-archive: the static library's global *_VAR constructors register the
# parameters, and every internal symbol the tool uses must be present even
# when nothing else in that object is referenced.
target_link_libraries(tessdump PRIVATE
  "-Wl,--whole-archive" "${TESSERACT_STATIC_LIB}" "-Wl,--no-whole-archive"
  "${LEPTONICA_LIBRARY}" pthread m)
# The archive keeps bin/ and lib/ side by side, so the installed binary finds
# libleptonica.so (and libtesseract.so if it were needed) in the archive.
set_target_properties(tessdump PROPERTIES BUILD_RPATH "" INSTALL_RPATH "\$ORIGIN/../lib")
install(TARGETS tessdump RUNTIME DESTINATION bin)
