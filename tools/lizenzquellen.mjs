// Was im Paket ausgeliefert wird, seinen Lizenztext aber nicht selbst mitbringt: Texte aus den Quellen genau dieser Fassung (lizenzen/texte).
// Alles andere (npm, .NET-Laufzeit) liest tools/lizenzen.mjs aus den Paketen selbst.
const gh = (repo, ref, datei) => `https://raw.githubusercontent.com/${repo}/${ref}/${datei}`
const chromium = (repo, ref, datei) => `https://chromium.googlesource.com/${repo}/+/${ref}/${datei}?format=TEXT`

/** PDFium 162.0.8230 = Zweig chromium/8230, Stand des Commits; Fassungen der enthaltenen Bibliotheken aus dessen DEPS. */
const PDFIUM = '2be387ab2df44893ceeafda0a692c20c48bad941'
const pdfium = (datei) => `https://pdfium.googlesource.com/pdfium/+/${PDFIUM}/${datei}?format=TEXT`
const llvm = 'external/github.com/llvm/llvm-project'
/** Quellstand der Linux-Fassung von NAPS2.Tesseract.Binaries 1.5.0 (Untermodule des Commits 638c2e40). */
const T = {
  tesseract: '7e548e6eff172f38f97664afe7f7ce40db36c8d6', leptonica: '13275a278eb55b5746e33f95fbf5a2c8f604b3ab', jpeg: '7b4993786d856cbccabfc0ed2f923ba000e326cc', png: 'cd952f49f95bb27154ae77dbb103032d95f6e580',
  zlib: '99623ef7097352da7993ba614161fd6a311e046e',
}

/** Lizenzvermerk aus einer HTML-Seite: der sichtbare Text von `von` bis `bis`, beides eingeschlossen. */
const auszug = (url, von, bis) => ({ url, von, bis })
const PDFPIG = 'src/UglyToad.PdfPig.Fonts/Resources/AdobeFontMetrics/MustRead.html'

/** `paket`: NuGet-Paket, mit dem es kommt. `texte`: Dateiname in lizenzen/texte → Quelle. */
export const QUELLEN = [
  ...[['Microsoft.EntityFrameworkCore', 'dotnet/efcore'], ['Microsoft.EntityFrameworkCore.Abstractions', 'dotnet/efcore'], ['Microsoft.EntityFrameworkCore.Relational', 'dotnet/efcore'],
    ['Microsoft.AspNetCore.DataProtection.EntityFrameworkCore', 'dotnet/aspnetcore'], ['Microsoft.AspNetCore.Identity.EntityFrameworkCore', 'dotnet/aspnetcore']]
    .map(([paket, repo]) => ({ paket, fassung: '10.0.16', name: paket, lizenz: 'MIT', texte: { [`${repo.split('/')[1]}.txt`]: gh(repo, 'v10.0.16', 'LICENSE.txt') } })),
  { paket: 'Npgsql', fassung: '10.0.4', name: 'Npgsql', lizenz: 'PostgreSQL', texte: { 'npgsql.txt': gh('npgsql/npgsql', 'v10.0.4', 'LICENSE') } },
  { paket: 'Npgsql.EntityFrameworkCore.PostgreSQL', fassung: '10.0.4', name: 'Npgsql.EntityFrameworkCore.PostgreSQL', lizenz: 'PostgreSQL', texte: { 'efcore-pg.txt': gh('npgsql/efcore.pg', 'v10.0.4', 'LICENSE') } },

  // PdfPig bringt Schriftmaße, Zeichenlisten, CMaps und ein Farbprofil als eingebettete Daten mit.
  ...[
    ['PdfPig', '0.1.16', 'Apache-2.0', { 'pdfpig.txt': gh('UglyToad/PdfPig', 'v0.1.16', 'LICENSE'), 'pdfpig-hinweise.txt': gh('UglyToad/PdfPig', 'v0.1.16', 'NOTICES.txt') }],
    ['Adobe Glyph List und Zapf Dingbats Glyph List', '2.0', 'BSD-3-Clause', { 'adobe-glyphlist.txt': gh('adobe-type-tools/agl-aglfn', '4036a9ca80a62f64f9de4f7321a9a045ad0ecfd6', 'LICENSE.md') }],
    ['Adobe Core 14 AFM (Schriftmaße)', 'PdfPig 0.1.16', 'APAFML', { 'adobe-afm.txt': auszug(gh('UglyToad/PdfPig', 'v0.1.16', PDFPIG), 'This file and the 14 PostScript(R) AFM files', 'the use of the AFM files.') }],
    ['Adobe CMap Resources', 'PdfPig 0.1.16', 'BSD-3-Clause', { 'adobe-cmap.txt': gh('adobe-type-tools/cmap-resources', 'f5cf3bca7fdfeaceb77aa82847e974f2306c20b4', 'LICENSE.md') }],
    ['Farbprofil sRGB2014.icc (International Color Consortium)', '2015', 'ICC (ohne Einschränkung nutzbar)', { 'icc-profil.txt': auszug('https://www.color.org/profiles2.xalter', 'This profile is made available by the International Color Consortium', 'misrepresented as the original profile.') }],
  ].map(([name, fassung, lizenz, texte]) => ({ paket: 'PdfPig', fassungPaket: '0.1.16', name, fassung, lizenz, texte })),

  ...['bblanchon.PDFium.Win32', 'bblanchon.PDFium.Linux'].flatMap((paket) => [
    ['PDFium (pdfium.dll, libpdfium.so)', '162.0.8230', 'BSD-3-Clause und Apache-2.0', { 'pdfium.txt': pdfium('LICENSE') }],
    ['pdfium-binaries (Bau der Bibliothek)', '162.0.8230', 'MIT', { 'pdfium-binaries.txt': gh('bblanchon/pdfium-binaries', '018c58ea758f39421fddb5cde54adc22e3645a1b', 'LICENSE') }],
    ['Abseil', '2ff965e7', 'Apache-2.0', { 'pdfium-abseil.txt': chromium('chromium/src/third_party/abseil-cpp', '2ff965e713ee3f268495ae3f07e45611837d4810', 'LICENSE') }],
    ['Anti-Grain Geometry', '2.3', 'Anti-Grain Geometry (freizügig; erst 2.5 steht unter GPL)', { 'pdfium-agg23.txt': pdfium('third_party/agg23/copying') }],
    ['Brotli', 'c4af64aa', 'MIT', { 'pdfium-brotli.txt': chromium('chromium/src/third_party/brotli', 'c4af64aa2d6d78ae01849833e945089061a655e6', 'src/LICENSE') }],
    ['Dragonbox', 'beeeef91', 'Apache-2.0 mit LLVM-Ausnahme oder BSL-1.0', { 'pdfium-dragonbox.txt': chromium('external/github.com/jk-jeon/dragonbox', 'beeeef91cf6fef89a4d4ba5e95d47ca64ccb3a44', 'LICENSE-Boost') }],
    ['fast_float', 'dd25733f', 'MIT', { 'pdfium-fast-float.txt': chromium('external/github.com/fastfloat/fast_float', 'dd25733fc73159330a883da357632ca517e17703', 'LICENSE-MIT') }],
    ['FreeType', '28c9638d', 'FreeType License (FTL; gewählt statt GPL-2.0)', { 'pdfium-freetype.txt': chromium('chromium/src/third_party/freetype2', '28c9638df3886c45ef9ff59c2d2179d627c0301d', 'docs/FTL.TXT') }],
    ['HarfBuzz', 'c8f3caa9', 'MIT (Old MIT)', { 'pdfium-harfbuzz.txt': chromium('external/github.com/harfbuzz/harfbuzz', 'c8f3caa93552614c7f2dac71d506671fbe07dacf', 'COPYING') }],
    ['Highway', '2607d3b5', 'Apache-2.0 und BSD-3-Clause', { 'pdfium-highway.txt': chromium('external/github.com/google/highway', '2607d3b5b0113992fe84d3848859eae13b3b52c1', 'LICENSE') }],
    ['ICU', '78 (d3c612f4)', 'Unicode-3.0 und weitere, siehe Text', { 'pdfium-icu.txt': chromium('chromium/deps/icu', 'd3c612f4414600bd06a68db89944df130b5bc248', 'LICENSE') }],
    ['Little CMS', 'PDFium 2be387ab', 'MIT', { 'pdfium-lcms.txt': pdfium('third_party/lcms/src/LICENSE') }],
    ['libjpeg-turbo', '640f254a', 'IJG, BSD-3-Clause, Zlib', { 'pdfium-libjpeg-turbo.txt': chromium('chromium/deps/libjpeg_turbo', '640f254ad0fa03f6b1f29f89b7dd9366f2f6e533', 'LICENSE.md'), 'pdfium-libjpeg-turbo-ijg.txt': chromium('chromium/deps/libjpeg_turbo', '640f254ad0fa03f6b1f29f89b7dd9366f2f6e533', 'README.ijg') }],
    ['OpenJPEG', 'PDFium 2be387ab', 'BSD-2-Clause', { 'pdfium-openjpeg.txt': pdfium('third_party/libopenjpeg/src/LICENSE') }],
    ['libyuv', '8fde69a1', 'BSD-3-Clause', { 'pdfium-libyuv.txt': chromium('libyuv/libyuv', '8fde69a1903629131d371cc072e6409cbe646014', 'LICENSE') }],
    ['simdutf', 'f7356eed', 'MIT oder Apache-2.0', { 'pdfium-simdutf.txt': chromium('chromium/src/third_party/simdutf', 'f7356eed293f8208c40b3c1b344a50bd70971983', 'LICENSE') }],
    ['zlib (Chromium)', '02826dbe', 'Zlib', { 'pdfium-zlib.txt': chromium('chromium/src/third_party/zlib', '02826dbec8efeccfcd8960142c75fd704f0ddd03', 'LICENSE') }],
    ['LLVM libc++, libc++abi, libc', '21f8f8ad, 2c724179, a2c62668', 'Apache-2.0 mit LLVM-Ausnahme', { 'pdfium-libcxx.txt': chromium(`${llvm}/libcxx`, '21f8f8ad426991333a478901f983ee778262a2bb', 'LICENSE.TXT'), 'pdfium-libcxxabi.txt': chromium(`${llvm}/libcxxabi`, '2c724179b05bf30cbde94b8220485d0b0912f977', 'LICENSE.TXT'), 'pdfium-llvm-libc.txt': chromium(`${llvm}/libc`, 'a2c6266803b7208fa36f443bac0fd40279ea35c8', 'LICENSE.TXT') }],
  ].map(([name, fassung, lizenz, texte]) => ({ paket, fassungPaket: '162.0.8230', name, fassung, lizenz, texte }))),

  ...[
    ['Tesseract OCR (tesseract.exe, tesseract)', '5.5.4', 'Apache-2.0', { 'tesseract.txt': gh('tesseract-ocr/tesseract', T.tesseract, 'LICENSE'), 'tesseract-autoren.txt': gh('tesseract-ocr/tesseract', T.tesseract, 'AUTHORS') }],
    ['naps2-tesseract (Bau des Programms)', '1.5.0', 'Apache-2.0', { 'naps2-tesseract.txt': gh('cyanfish/naps2-tesseract', '638c2e40b54eb2b30b00898e12a514448462da63', 'LICENSE') }],
    ['Leptonica', '1.87.0', 'BSD-2-Clause', { 'leptonica.txt': gh('DanBloomberg/leptonica', T.leptonica, 'leptonica-license.txt') }],
    ['libjpeg-turbo', '3.2.1', 'IJG und BSD-3-Clause', { 'libjpeg-turbo.txt': gh('libjpeg-turbo/libjpeg-turbo', T.jpeg, 'LICENSE.md'), 'libjpeg-turbo-ijg.txt': gh('libjpeg-turbo/libjpeg-turbo', T.jpeg, 'README.ijg') }],
    ['libpng', '1.6.59', 'libpng-2.0', { 'libpng.txt': gh('pnggroup/libpng', T.png, 'LICENSE') }],
    ['zlib', '1.4', 'Zlib', { 'zlib.txt': gh('madler/zlib', T.zlib, 'LICENSE') }],
    ['LibTIFF (nur Windows)', '4.7.2', 'libtiff', { 'libtiff.txt': 'https://gitlab.com/libtiff/libtiff/-/raw/v4.7.2/LICENSE.md' }],
    ['GIFLIB (nur Windows)', '6.1.3', 'MIT', { 'giflib.txt': 'https://sourceforge.net/p/giflib/code/ci/6.1.3/tree/COPYING?format=raw' }],
    ['libwebp (nur Windows)', '1.6.0', 'BSD-3-Clause', { 'libwebp.txt': gh('webmproject/libwebp', 'v1.6.0', 'COPYING'), 'libwebp-patente.txt': gh('webmproject/libwebp', 'v1.6.0', 'PATENTS') }],
    ['OpenJPEG (nur Windows)', '2.5.4', 'BSD-2-Clause', { 'openjpeg.txt': gh('uclouvain/openjpeg', 'v2.5.4', 'LICENSE') }],
    ['liblzma aus XZ Utils (nur Windows)', '5.8.4', '0BSD', { 'liblzma.txt': gh('tukaani-project/xz', 'v5.8.4', 'COPYING.0BSD') }],
    ['cpu_features (nur Windows)', '0.11.0', 'Apache-2.0', { 'cpu-features.txt': gh('google/cpu_features', 'v0.11.0', 'LICENSE') }],
    ['libspng (nur Windows)', '0.7.4', 'BSD-2-Clause und libpng-2.0', { 'libspng.txt': gh('randy408/libspng', 'v0.7.4', 'LICENSE') }],
  ].map(([name, fassung, lizenz, texte]) => ({ paket: 'NAPS2.Tesseract.Binaries', fassungPaket: '1.5.0', name, fassung, lizenz, texte })),

  ...['German', 'English'].map((s) => ({ paket: `TesseractOCR.Languages.${s}`, fassungPaket: '1.0.0', name: `Sprachdaten ${s === 'German' ? 'deu' : 'eng'}.traineddata (tessdata_fast)`, fassung: '1.0.0', lizenz: 'Apache-2.0', texte: { 'tessdata-fast.txt': gh('tesseract-ocr/tessdata_fast', 'main', 'LICENSE') } })),
]
