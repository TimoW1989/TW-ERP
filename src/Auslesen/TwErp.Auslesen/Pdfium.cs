using System.Reflection;
using System.Runtime.InteropServices;

namespace TwErp.Auslesen;

/// <summary>Die wenigen Aufrufe der PDF-Bibliothek, die gebraucht werden.</summary>
internal static partial class Pdfium
{
    private const string Bibliothek = "pdfium";

    /// <summary>Rechteck in PDF-Punkten, Ursprung unten links.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Rechteck
    {
        public float Links, Oben, Rechts, Unten;
    }

    public static string Beiwerk(string datei) => Path.Combine(AppContext.BaseDirectory, "auslesen", datei);

    static Pdfium() => NativeLibrary.SetDllImportResolver(typeof(Pdfium).Assembly, (name, _, _) =>
        name == Bibliothek ? NativeLibrary.Load(Beiwerk(OperatingSystem.IsWindows() ? "pdfium.dll" : OperatingSystem.IsMacOS() ? "libpdfium.dylib" : "libpdfium.so"), Assembly.GetExecutingAssembly(), DllImportSearchPath.System32) : 0);

    [LibraryImport(Bibliothek)]
    public static partial void FPDF_InitLibrary();

    [LibraryImport(Bibliothek)]
    public static partial nint FPDF_LoadMemDocument64(nint daten, nuint laenge, nint kennwort);

    [LibraryImport(Bibliothek)]
    public static partial uint FPDF_GetLastError();

    [LibraryImport(Bibliothek)]
    public static partial int FPDF_GetPageCount(nint dokument);

    [LibraryImport(Bibliothek)]
    public static partial nint FPDF_LoadPage(nint dokument, int seite);

    [LibraryImport(Bibliothek)]
    public static partial void FPDF_ClosePage(nint seite);

    [LibraryImport(Bibliothek)]
    public static partial float FPDF_GetPageWidthF(nint seite);

    [LibraryImport(Bibliothek)]
    public static partial float FPDF_GetPageHeightF(nint seite);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFPage_GetRotation(nint seite);

    [LibraryImport(Bibliothek)]
    public static partial int FPDF_PageToDevice(nint seite, int x, int y, int breite, int hoehe, int drehung, double seiteX, double seiteY, out int geraetX, out int geraetY);

    [LibraryImport(Bibliothek)]
    public static partial nint FPDFText_LoadPage(nint seite);

    [LibraryImport(Bibliothek)]
    public static partial void FPDFText_ClosePage(nint text);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFText_CountChars(nint text);

    [LibraryImport(Bibliothek)]
    public static partial uint FPDFText_GetUnicode(nint text, int zeichen);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFText_IsGenerated(nint text, int zeichen);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFText_HasUnicodeMapError(nint text, int zeichen);

    [LibraryImport(Bibliothek)]
    public static partial float FPDFText_GetCharAngle(nint text, int zeichen);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFText_GetLooseCharBox(nint text, int zeichen, out Rechteck rechteck);

    [LibraryImport(Bibliothek)]
    public static partial nint FPDFText_GetTextObject(nint text, int zeichen);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFTextObj_GetTextRenderMode(nint objekt);

    [LibraryImport(Bibliothek)]
    public static partial nint FPDFBitmap_CreateEx(int breite, int hoehe, int format, nint daten, int zeilenlaenge);

    [LibraryImport(Bibliothek)]
    public static partial int FPDFBitmap_FillRect(nint bild, int x, int y, int breite, int hoehe, uint farbe);

    [LibraryImport(Bibliothek)]
    public static partial void FPDF_RenderPageBitmap(nint bild, nint seite, int x, int y, int breite, int hoehe, int drehung, int merkmale);

    [LibraryImport(Bibliothek)]
    public static partial void FPDFBitmap_Destroy(nint bild);
}
