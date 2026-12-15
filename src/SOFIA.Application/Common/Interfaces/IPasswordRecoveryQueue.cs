namespace SOFIA.Application.Common.Interfaces;

// Recovery work runs outside the request so the answer takes the same time whether or not the email is known
public interface IPasswordRecoveryQueue
{
    bool TryEnqueue(string email);
}
