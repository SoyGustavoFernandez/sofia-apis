namespace SOFIA.Application.Sunat.Contracts;

// Downloaded XML, CDR or PDF
public sealed record SunatFile(byte[] Content, string ContentType, string FileName);
