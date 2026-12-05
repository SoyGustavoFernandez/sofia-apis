using SOFIA.Application.Sunat.Contracts;

namespace SOFIA.Application.Common.Interfaces;

// Billing API of SUNAT documents, the API key travels per call because it belongs to the company
public interface ISunatBillingClient
{
    // False when no base URL is configured, every call then fails without leaving the process
    bool Habilitado { get; }

    // Posts a stored payload byte for byte to one of the SunatRutas issue routes
    Task<SunatApiResponse<SunatDocumentResponse>> EmitirAsync(string ruta, string payloadJson, string apiKey, CancellationToken cancellationToken);

    Task<SunatApiResponse<SunatVoidResponse>> AnularAsync(SunatVoidRequest baja, string apiKey, CancellationToken cancellationToken);

    Task<SunatApiResponse<SunatVoidBatch>> ConsultarBajaAsync(Guid loteId, string apiKey, CancellationToken cancellationToken);

    Task<SunatApiResponse<SunatDocumentResponse>> ConsultarAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken);

    Task<SunatApiResponse<SunatFile>> DescargarXmlAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken);

    Task<SunatApiResponse<SunatFile>> DescargarCdrAsync(Guid documentoId, string apiKey, CancellationToken cancellationToken);

    // The format is one of the FormatoImpresion values
    Task<SunatApiResponse<SunatFile>> DescargarPdfAsync(Guid documentoId, string formato, string apiKey, CancellationToken cancellationToken);
}
