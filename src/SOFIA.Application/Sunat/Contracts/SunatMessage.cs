namespace SOFIA.Application.Sunat.Contracts;

// Code and message of an error or a warning
public sealed record SunatMessage(string Code, string Message);
