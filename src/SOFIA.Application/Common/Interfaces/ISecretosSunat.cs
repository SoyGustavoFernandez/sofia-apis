using SOFIA.Application.Sunat;
using SOFIA.Domain.Common;

namespace SOFIA.Application.Common.Interfaces;

// Encrypts the billing secrets of one company, a value only opens for the same company and purpose
public interface ISecretosSunat
{
    Result<string> Cifrar(string valor, Guid empresaId, PropositoSecretoSunat proposito);

    Result<string> Descifrar(string cifrado, Guid empresaId, PropositoSecretoSunat proposito);
}
