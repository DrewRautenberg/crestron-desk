using System;
using System.Collections.Generic;

namespace Desk
{
    /// <summary>Runs an action later. The program uses CTimer; tests use a fake clock.</summary>
    public interface ITimers
    {
        /// <summary>Run action after the delay. Disposing the result cancels it.</summary>
        IDisposable After(int milliseconds, Action action);
    }

    /// <summary>
    /// Turns raw "signal detected" reports from the video switchers into settled per-input changes.
    /// An HDMI input has signal if any online switcher sees it there. A change must hold for a while
    /// before it counts, so a laptop waking or renegotiating doesn't flip the desk. The burst of reports
    /// when a switcher comes online is taken as the starting state, not as anything being plugged in.
    /// No Crestron dependencies.
    /// </summary>
    public sealed class SignalWatcher
    {
        public const int DefaultGainMs = 3000;      // signal must hold this long to count as arrived
        public const int DefaultLossMs = 10000;     // and be gone this long to count as left
        public const int DefaultBaselineMs = 5000;  // reports this soon after a switcher comes online are its starting state

        private readonly object _lock = new object();
        private readonly ITimers _timers;
        private readonly int _gainMs, _lossMs, _baselineMs;
        private readonly bool[] _online;
        private readonly bool[] _baselining;
        private readonly IDisposable[] _baselineTimers;
        private readonly Dictionary<int, bool>[] _raw;              // per switcher: HDMI input -> detected
        private readonly Dictionary<int, bool> _settled = new Dictionary<int, bool>();
        private readonly Dictionary<int, Pending> _pending = new Dictionary<int, Pending>();

        private struct Change { public int Input; public bool Present; public bool Real; }

        /// <summary>
        /// Raised when an input's settled signal changes: (HDMI input, has signal, real). real is true when
        /// something actually arrived or left, and false when the change is only a switcher's starting
        /// state or a switcher going offline: show it, but don't act on it.
        /// </summary>
        public event Action<int, bool, bool> SignalChanged;

        public SignalWatcher(int switcherCount, ITimers timers,
            int gainMs = DefaultGainMs, int lossMs = DefaultLossMs, int baselineMs = DefaultBaselineMs)
        {
            _timers = timers;
            _gainMs = gainMs;
            _lossMs = lossMs;
            _baselineMs = baselineMs;
            _online = new bool[switcherCount];
            _baselining = new bool[switcherCount];
            _baselineTimers = new IDisposable[switcherCount];
            _raw = new Dictionary<int, bool>[switcherCount];
            for (int i = 0; i < switcherCount; i++)
                _raw[i] = new Dictionary<int, bool>();
        }

        /// <summary>The settled state: does any online switcher see signal on this HDMI input?</summary>
        public bool HasSignal(int hdmiInput)
        {
            lock (_lock)
                return _settled.TryGetValue(hdmiInput, out bool present) && present;
        }

        /// <summary>A switcher came online or went offline (index as given to the constructor).</summary>
        public void SwitcherOnline(int switcher, bool online)
        {
            var changes = new List<Change>();
            lock (_lock)
            {
                _online[switcher] = online;
                _baselineTimers[switcher]?.Dispose();
                _baselineTimers[switcher] = null;
                _baselining[switcher] = online;
                if (online)
                {
                    _baselineTimers[switcher] = _timers.After(_baselineMs, () =>
                    {
                        lock (_lock) _baselining[switcher] = false;
                    });
                }
                else
                {
                    // Losing a switcher isn't anyone unplugging: forget its inputs without raising anything.
                    var inputs = new List<int>(_raw[switcher].Keys);
                    _raw[switcher].Clear();
                    foreach (int input in inputs)
                        Recompute(input, silent: true, changes);
                }
            }
            Raise(changes);
        }

        /// <summary>A switcher reports whether it sees signal on one of its HDMI inputs.</summary>
        public void Report(int switcher, int hdmiInput, bool detected)
        {
            var changes = new List<Change>();
            lock (_lock)
            {
                if (!_online[switcher])
                    return;
                _raw[switcher][hdmiInput] = detected;
                Recompute(hdmiInput, silent: _baselining[switcher], changes);
            }
            Raise(changes);
        }

        // Called with _lock held. Settled changes to raise go in changes, raised after the lock is let go.
        private void Recompute(int input, bool silent, List<Change> changes)
        {
            bool now = AnySees(input);
            bool settled = _settled.TryGetValue(input, out bool s) && s;

            if (now == settled)
            {
                CancelPending(input);       // it went back before the delay ran out
                return;
            }
            if (silent)
            {
                CancelPending(input);
                _settled[input] = now;      // starting state: take it as it is
                changes.Add(new Change { Input = input, Present = now, Real = false });
                return;
            }
            if (_pending.TryGetValue(input, out var pending) && pending.Target == now)
                return;                     // already waiting for this change

            CancelPending(input);
            var p = new Pending { Target = now };
            _pending[input] = p;
            p.Timer = _timers.After(now ? _gainMs : _lossMs, () => Settle(input, p));
        }

        private void Settle(int input, Pending p)
        {
            var changes = new List<Change>();
            lock (_lock)
            {
                if (!_pending.TryGetValue(input, out var current) || current != p)
                    return;                 // cancelled or replaced
                _pending.Remove(input);
                _settled[input] = p.Target;
                changes.Add(new Change { Input = input, Present = p.Target, Real = true });
            }
            Raise(changes);
        }

        private bool AnySees(int input)
        {
            for (int i = 0; i < _raw.Length; i++)
                if (_online[i] && _raw[i].TryGetValue(input, out bool d) && d)
                    return true;
            return false;
        }

        private void CancelPending(int input)
        {
            if (_pending.TryGetValue(input, out var p))
            {
                p.Timer?.Dispose();
                _pending.Remove(input);
            }
        }

        private void Raise(List<Change> changes)
        {
            foreach (var c in changes)
                SignalChanged?.Invoke(c.Input, c.Present, c.Real);
        }

        private sealed class Pending
        {
            public bool Target;
            public IDisposable Timer;
        }
    }
}
