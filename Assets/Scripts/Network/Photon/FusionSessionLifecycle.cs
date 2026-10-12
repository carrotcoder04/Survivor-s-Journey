using System.Threading;
using System.Threading.Tasks;
using Fusion;

namespace Network.Photon
{
    /// <summary>
    /// Awaits one Fusion StartGame operation and makes cancellation explicit.
    /// </summary>
    public sealed class FusionSessionLifecycle
    {
        public async Task<StartGameResult> StartAsync(
            NetworkRunner runner,
            StartGameArgs arguments,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StartGameResult result = await runner.StartGame(arguments);
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
    }
}
