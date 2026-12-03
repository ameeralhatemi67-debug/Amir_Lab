# Capability map

Generated from `Toolbox.Core/Actions/CapabilityMap.cs` with `ftb caps --markdown`. Do not edit by hand, except the hand-written section at the end (Resize to a size).
Each entry is a defined operation; the *Meaning* column states exactly what the result contains.
HEIC input is accepted only when Windows' HEIF and HEVC codecs are installed (checked at runtime by the desktop app).
Text recognition (OCR) uses the recogniser built into Windows and needs the Arabic and/or English "Optical character recognition" language feature installed in Windows; accuracy is measured in OCR_EVALUATION.md.
*Status* is the state of the build that generated this file; see IMPLEMENTATION_STATUS.md for evidence.

## Convert

| Action | Accepts | Produces | Meaning | Limitations | Status |
|---|---|---|---|---|---|
| **Render pages as JPG**<br>`pdf.render-jpg` | PDF | JPG | A JPEG picture of each selected page. Text in the picture is no longer selectable. | One image per page; multi-page documents ask which pages to export.<br>Password-protected PDFs are not supported yet. | Working |
| **Render pages as PNG**<br>`pdf.render-png` | PDF | PNG | A lossless PNG picture of each selected page. Text in the picture is no longer selectable. | One image per page; multi-page documents ask which pages to export. | Working |
| **Extract existing text to TXT**<br>`pdf.text-txt` | PDF | TXT | The text already stored in the PDF, saved as a UTF-8 text file. Pages are separated by a form-feed character. | Scanned pages have no text layer and produce no text; use Text (OCR) in the Tools ring to recognise scans.<br>Reading order follows the PDF's internal order and may differ from the visual order in complex layouts. | Working |
| **Extract text to Word (text only)**<br>`pdf.text-docx` | PDF | DOCX | A Word document containing the PDF's existing text as plain paragraphs, one section per page. Layout, fonts, images and tables are not reproduced. | Not a layout-preserving PDF-to-Word conversion.<br>Scanned pages without a text layer produce empty pages.<br>Arabic paragraphs are marked right-to-left; mixed-direction lines keep the PDF's character order. | Working |
| **Convert to JPG**<br>`image.to-jpg` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | JPG | A JPEG image. Transparent areas are filled with the background colour. | JPEG has no transparency.<br>Animated images keep only the first frame. | Working |
| **Convert to PNG**<br>`image.to-png` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | PNG | A lossless PNG image. Transparency is preserved. | Animated images keep only the first frame.<br>PNG files of photos are usually much larger than JPEG. | Working |
| **Convert to WebP**<br>`image.to-webp` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | WebP | A WebP image for the web. Transparency is preserved. | Animated images keep only the first frame. | Working |
| **Convert to AVIF**<br>`image.to-avif` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | AVIF | An AVIF (AV1) image: small files at good quality. Transparency is preserved. | Encoding is slower than JPEG or WebP.<br>Older software may not open AVIF files. | Working |
| **Convert to TIFF**<br>`image.to-tiff` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | TIFF | A TIFF image with lossless LZW compression. Transparency is preserved. | Animated images keep only the first frame. | Working |
| **Convert to BMP**<br>`image.to-bmp` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | BMP | An uncompressed 24-bit BMP image. Transparent areas are filled with the background colour. | BMP has no transparency and no metadata.<br>Files are large. | Working |
| **Place images in a PDF**<br>`image.to-pdf` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | PDF | One PDF with each image on its own page, in file-name order. The pictures are embedded; their text is not recognised. | JPEG images are embedded without re-encoding; other formats are embedded losslessly.<br>The PDF is not searchable; use Make a searchable PDF (Tools ring or palette) for that. | Working |
| **Place images in a Word document**<br>`image.to-docx` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | DOCX | A Word document containing the images, one per page, scaled to fit. This does not convert pictures of text into editable text. | Images are embedded as pictures; no OCR is performed. | Working |

## Tools

| Action | Accepts | Produces | Meaning | Limitations | Status |
|---|---|---|---|---|---|
| **Compress image**<br>`tool.compress` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | A smaller copy using lossless optimisation, a chosen quality, or a target file size. The result reports whether the target was met. | PDF compression is not available yet. | Editor (desktop app) |
| **Inspect or remove metadata**<br>`tool.metadata` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | Shows EXIF, GPS, XMP, IPTC and colour-profile data (for PDFs: the document information) and saves a copy without the categories you remove. Visible content is not changed. | For PDFs, removes the document-information dictionary and XMP stream only; attachments, form data and annotations are kept.<br>Metadata removal does not remove identifying information visible in the content itself. | Working |
| **Adjust and resize**<br>`tool.edit` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | A copy with brightness, contrast, saturation, sharpening, rotation or size changes applied. | For a PDF, one chosen page is rendered and the result is an image, not a PDF. | Editor (desktop app) |
| **Annotate**<br>`tool.annotate` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | A copy with arrows, shapes, highlights, numbered markers or text drawn into the pixels. | For a PDF, one chosen page is rendered and the result is an image, not a PDF. | Editor (desktop app) |
| **Add background**<br>`tool.background` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | PNG | The image placed on a styled canvas (gradient, colour or picture) with padding, rounded corners and shadow. This is decorative framing, not subject cut-out. | For a PDF, one chosen page is rendered and the result is an image, not a PDF. | Editor (desktop app) |
| **Crop**<br>`tool.crop` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | A copy containing only the selected rectangle, optionally constrained to an aspect ratio. | For a PDF, one chosen page is rendered and the result is an image, not a PDF. | Editor (desktop app) |
| **Blur or hide**<br>`tool.redact` | JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | A copy with chosen areas blurred, pixelated or covered with solid colour in the exported pixels. Click a word to hide it, drag across text, or let it find e-mails, phone numbers, card numbers, IBANs, IP addresses and keys. Blur and pixelate hide from a glance; Solid is the secure choice. | Redacts pictures only. PDF redaction (removing underlying text) is not available.<br>Metadata is not changed by redaction; use Metadata to remove it. | Editor (desktop app) |
| **Recognise text (Arabic/English)**<br>`ocr.image-text` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | TXT | Text recognised on this computer from the picture or scanned pages, in reading order (Arabic right-to-left), saved as UTF-8 text. PDF pages that already have selectable text use it as is. | Recognition is not perfect; check names, numbers and codes. Measured accuracy is in docs/OCR_EVALUATION.md.<br>Printed text only; handwriting is not supported.<br>Tables and multi-column layouts may be read in the wrong order; no layout is reproduced. | Working |
| **Make a searchable PDF**<br>`ocr.searchable-pdf` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | PDF | A copy of the PDF (or a new PDF from a picture) with an invisible recognised-text layer, so it can be searched and copied. PDF pages are kept as they are; pages that already have selectable text are not recognised again. | The visible page is unchanged, so recognition mistakes are only in the hidden text layer; search and copy to check it.<br>PDF viewers rebuild right-to-left reading order themselves: some (including Chromium-based ones) reorder codes such as AB1234 inside Arabic lines when copying. The TXT action gives the exact recognised text.<br>PDFs whose pages cannot be copied are recreated from page images (noted when it happens). Password-protected PDFs are not supported. | Working |
| **Edit PDF**<br>`pdf.edit` | PDF | PDF | Add text, drawings, highlights, pictures, signatures and white cover; turn, reorder, remove pages or add pages from other PDFs. The result is a PDF. | Saved as a new PDF beside the original, which is never changed. Pages keep their text, links and quality.<br>Existing text cannot be retyped in place: cover it with white and type over it.<br>Password-protected PDFs are not supported yet. | Editor (desktop app) |
| **Sign PDF**<br>`pdf.sign` | PDF | PDF | Place a drawn, typed or picture signature on any page. Signatures you make are kept for next time on this PC. | Saved as a new PDF beside the original, which is never changed. Pages keep their text, links and quality.<br>A drawn signature is a picture of a signature, not a certificate-based digital signature. | Editor (desktop app) |
| **Organise pages**<br>`pdf.pages` | PDF | PDF | Reorder, turn and remove pages, or add pages from other PDFs, then save the result as one PDF. | Saved as a new PDF beside the original, which is never changed. Pages keep their text, links and quality. | Editor (desktop app) |
| **Dark copy**<br>`pdf.dark` | PDF | PDF | A copy for reading in the dark: white pages become black and black text white. The pages stay vector and searchable; photos and figures keep their colours unless you choose otherwise. | For reading on a screen; printing it uses a lot of ink.<br>Comments and form fields drawn on top of the page keep their colours.<br>It relies on PDF transparency: very old viewers may show the page unchanged. | Working |
| **Export edited image**<br>`studio.export` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | PNG | Renders the editing session (crop, adjustments, background, annotations, redactions) from the original-quality source. | — | Working |
| **Save edited PDF**<br>`pdf.save-edits` | PDF | PDF | Writes the PDF editor's result as a new PDF beside the original: the pages in their new order and turns, with what was added drawn on them. The original is not changed. | — | Working |

## Recipes

| Action | Accepts | Produces | Meaning | Limitations | Status |
|---|---|---|---|---|---|
| **Run recipe**<br>`recipe.run` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | Runs a saved sequence of steps. Intermediate files are temporary and removed; only the final results are saved, then checked against the recipe's requirements. | — | Working |
| **Run recipe**<br>`recipe.run-combined` | PDF, JPG, PNG, WebP, AVIF, HEIC, TIFF, GIF, BMP, SVG | same as input | Runs a saved sequence of steps. Intermediate files are temporary and removed; only the final results are saved, then checked against the recipe's requirements. | — | Working |

## Resize to a size (File Toolbox, 0.10.0)

Written by hand: this part is not generated from the capability map. It says what **Resize** (fit a file to a size you choose, from 500 KB to 25 MB or your own) does for each kind of file. The original is never changed; the result is a copy, and the window says whether the target was met and what was done, or why not. It stops at the first step that fits, and otherwise keeps the smallest result. Tested on generated files; see IMPLEMENTATION_STATUS.md.

| Type | What Resize does | What it leaves alone or cannot do |
|---|---|---|
| **JPG** | Lowers the quality, then the size. | — |
| **PNG** | Better compression, then a palette (dithered; transparency kept), then a smaller size. | A palette can show banding in photographs. |
| **BMP** | Saved as PNG, and the note says so. | — |
| **GIF, WebP (animated)** | Every frame is kept. | — |
| **TIFF** | Deflate, then JPEG inside the TIFF, then a smaller size. | — |
| **HEIC** | Saved as JPG, with a note. | Needs Windows' HEIF and HEVC codecs; without them it is refused with a reason. HEIC is not written. |
| **DOCX, PPTX, XLSX** | Lossless repack, then the pictures under `*/media/` re-encoded (JPEG quality 82 down to 42), then the long edge cut (2400 down to 1000). Names, extensions and order are kept. | Text, tables and charts are not changed. A PNG with transparency stays a PNG. |
| **ODT, ODP, ODS** | The same, for the pictures under `Pictures/`. `mimetype` stays first and stored. | — |
| **EPUB** | The same, for its images. | — |
| **PDF** | Photographs (JPEG RGB, grey and ICC with 1 or 3 channels; Flate 8-bit RGB and grey, with PNG predictors) become smaller JPEGs, in the same steps. The page count is checked. | Left as they are: 1-bit, indexed, CMYK, JPX, image masks, colour-key masks, pictures with Decode arrays and soft masks. A signed PDF is refused with a reason. Text and vector art are not changed. |
| **Audio:** MP3, M4A, AAC, WAV, WMA, FLAC, OGG, OGA, Opus | Saved as M4A or MP3 at a bitrate that should fit (32 to 320 kbps), with Windows' own transcoder. | Depends on the codecs on this PC. |
| **Video** | Not resized here; the window says why. | Longshot's own videos are resized from its Resolution flyout (Original, 1080p, 720p, 480p, percent). |
| **Text and other files** | Text and unrecognised files get a copy whose content is unchanged (they cannot be made smaller by re-encoding). | — |

Longshot's pictures have their own resolution control (25 to 200%, proportional by default); see DECISIONS.md.
