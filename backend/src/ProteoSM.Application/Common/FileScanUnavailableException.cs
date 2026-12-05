namespace ProteoSM.Application.Common;

/// <summary>The malware scanner gave no verdict; the upload is refused and the API returns 503 (ADR-0061).</summary>
public sealed class FileScanUnavailableException(Exception? innerException = null)
    : Exception("The file scanner is unavailable.", innerException);
