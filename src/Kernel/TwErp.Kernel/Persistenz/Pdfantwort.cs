using Microsoft.AspNetCore.Http;

namespace TwErp.Kernel.Persistenz;

/// <summary>PDF im Browser, ohne Zwischenspeicher und ohne Rechte des eigenen Ursprungs.</summary>
public sealed class Pdfantwort(ReadOnlyMemory<byte> pdf, string dateiname) : IResult
{
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var antwort = httpContext.Response;
        antwort.ContentType = "application/pdf";
        antwort.ContentLength = pdf.Length;
        antwort.Headers.ContentDisposition = $"inline; filename=\"{dateiname}\"";
        antwort.Headers.XContentTypeOptions = "nosniff";
        antwort.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'self'";
        antwort.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
        antwort.Headers["Referrer-Policy"] = "no-referrer";
        antwort.Headers.CacheControl = "no-store";
        await antwort.Body.WriteAsync(pdf, httpContext.RequestAborted);
    }
}
