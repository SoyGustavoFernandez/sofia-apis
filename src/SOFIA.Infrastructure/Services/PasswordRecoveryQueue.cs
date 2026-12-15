using System.Threading.Channels;
using SOFIA.Application.Common.Interfaces;

namespace SOFIA.Infrastructure.Services;

public sealed class PasswordRecoveryQueue : IPasswordRecoveryQueue
{
    private readonly Channel<string> _channel = Channel.CreateBounded<string>(new BoundedChannelOptions(200)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait,
    });

    public ChannelReader<string> Reader => _channel.Reader;

    // A full queue refuses new work instead of growing without limit
    public bool TryEnqueue(string email) => _channel.Writer.TryWrite(email);
}
