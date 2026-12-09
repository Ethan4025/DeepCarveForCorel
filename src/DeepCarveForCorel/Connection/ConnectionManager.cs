using System;
using System.Threading;
using System.Threading.Tasks;

namespace DeepCarve.Corel.Connection
{
    /// <summary>
    /// Owns the live connection lifecycle: connect when CorelDRAW launches, then heartbeat once an
    /// hour. "Connected" means signed in to DeepCarve: the heartbeat reads the sign-in again, and a
    /// sign-in or sign-out in between is passed on as it happens. The UI reflects the events.
    ///
    /// Everything lives in the add-on (no separate tray service) and runs only while Corel is open.
    /// </summary>
    public sealed class ConnectionManager : IDisposable
    {
        private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromHours(1);

        private readonly IDeepCarveClient _client;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly object _gate = new object();
        private bool? _last;                                 // what was last reported
        private Task _loop;

        public ConnectionManager(IDeepCarveClient client)
        {
            _client = client;
            // someone signed in or out (or another user signed in): always passed on
            _client.ConnectionChanged += (s, e) => Report(_client.IsConnected, true);
        }

        public event EventHandler<bool> ConnectionChanged;   // true = signed in to DeepCarve

        public bool IsConnected => _client.IsConnected;

        private void Report(bool connected, bool always)
        {
            lock (_gate)
            {
                if (!always && _last == connected) return;
                _last = connected;
            }
            try { ConnectionChanged?.Invoke(this, connected); } catch { /* a listener must not stop the connection */ }
        }

        public async Task StartAsync()
        {
            await SafeConnectAsync().ConfigureAwait(false);
            _loop = Task.Run(HeartbeatLoopAsync);
        }

        private async Task SafeConnectAsync()
        {
            try
            {
                await _client.ConnectAsync(_cts.Token).ConfigureAwait(false);
                Report(_client.IsConnected, false);
            }
            catch
            {
                Report(false, false);
            }
        }

        private async Task HeartbeatLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(HeartbeatInterval, _cts.Token).ConfigureAwait(false);
                }
                catch (TaskCanceledException) { break; }

                try
                {
                    var ok = await _client.HeartbeatAsync(_cts.Token).ConfigureAwait(false);
                    Report(ok && _client.IsConnected, false);
                }
                catch
                {
                    Report(_client.IsConnected, false);
                }
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }
            _cts.Dispose();
        }
    }
}
