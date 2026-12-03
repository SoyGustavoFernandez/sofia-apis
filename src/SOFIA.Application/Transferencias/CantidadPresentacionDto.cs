namespace SOFIA.Application.Transferencias;

// PresentacionId is null when the quantity is expressed in the base unit of the product
public sealed record CantidadPresentacionDto(Guid ProductoId, Guid? PresentacionId, decimal Cantidad);
