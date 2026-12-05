// Native reference driver for Tesseract 5.5.5 thresholding behavior.
#include <tesseract/baseapi.h>
#include <allheaders.h>

#include <cstdlib>

int main(int argc, char **argv) {
  if (argc != 6) {
    return 2;
  }

  const char *tessdata = argv[1];
  const char *image_path = argv[2];
  const char *output_path = argv[3];
  const char *method = argv[4];
  const int ppi = std::atoi(argv[5]);
  tesseract::TessBaseAPI api;
  if (api.Init(tessdata, "eng", tesseract::OEM_LSTM_ONLY) != 0) {
    return 3;
  }
  if (!api.SetVariable("thresholding_method", method)) {
    api.End();
    return 4;
  }

  Pix *source = pixRead(image_path);
  if (source == nullptr) {
    api.End();
    return 5;
  }
  api.SetImage(source);
  api.SetSourceResolution(ppi);
  api.SetRectangle(1, 1, pixGetWidth(source) - 2, pixGetHeight(source) - 2);
  Pix *binary = api.GetThresholdedImage();
  pixDestroy(&source);
  if (binary == nullptr) {
    api.End();
    return 6;
  }

  const int result = pixWrite(output_path, binary, IFF_PNM);
  pixDestroy(&binary);
  api.End();
  return result == 0 ? 0 : 7;
}
