using System;
using System.Collections.Generic;
using System.Linq;
using Desk;
using Xunit;

public class SignalWatcherTests
{
    private const int Dock = 2;
    private const int Left = 0, Right = 1;

    private readonly FakeClock _clock = new FakeClock();
    private readonly SignalWatcher _w;
    private readonly List<(int input, bool present, bool real)> _changes = new List<(int, bool, bool)>();
    private IEnumerable<(int input, bool present)> Real => _changes.Where(c => c.real).Select(c => (c.input, c.present));

    public SignalWatcherTests()
    {
        _w = new SignalWatcher(2, _clock, gainMs: 3000, lossMs: 10000, baselineMs: 5000);
        _w.SignalChanged += (input, present, real) => _changes.Add((input, present, real));
    }

    /// <summary>Both switchers online, past their starting-state window, with nothing on the dock input.</summary>
    private void Settled()
    {
        _w.SwitcherOnline(Left, true);
        _w.SwitcherOnline(Right, true);
        _w.Report(Left, Dock, false);
        _w.Report(Right, Dock, false);
        _clock.Advance(5000);
        _changes.Clear();
    }

    [Fact]
    public void Docking_counts_once_the_signal_has_held()
    {
        Settled();
        _w.Report(Left, Dock, true);

        _clock.Advance(2999);
        Assert.Empty(Real);
        Assert.False(_w.HasSignal(Dock));

        _clock.Advance(1);
        Assert.Equal(new[] { (Dock, true) }, Real);
        Assert.True(_w.HasSignal(Dock));
    }

    [Fact]
    public void A_short_blip_does_not_count()
    {
        Settled();
        _w.Report(Left, Dock, true);
        _clock.Advance(1000);
        _w.Report(Left, Dock, false);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.False(_w.HasSignal(Dock));
    }

    [Fact]
    public void Undocking_counts_after_the_longer_wait()
    {
        Settled();
        _w.Report(Left, Dock, true);
        _clock.Advance(3000);
        _changes.Clear();

        _w.Report(Left, Dock, false);
        _clock.Advance(9999);
        Assert.Empty(Real);
        Assert.True(_w.HasSignal(Dock));

        _clock.Advance(1);
        Assert.Equal(new[] { (Dock, false) }, Real);
    }

    [Fact]
    public void A_brief_dropout_while_docked_does_not_count()
    {
        // e.g. the laptop renegotiating HDCP or changing resolution
        Settled();
        _w.Report(Left, Dock, true);
        _clock.Advance(3000);
        _changes.Clear();

        _w.Report(Left, Dock, false);
        _clock.Advance(4000);
        _w.Report(Left, Dock, true);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.True(_w.HasSignal(Dock));
    }

    [Fact]
    public void Signal_on_either_switcher_counts()
    {
        Settled();
        _w.Report(Right, Dock, true);   // laptop driving only the right monitor
        _clock.Advance(3000);

        Assert.Equal(new[] { (Dock, true) }, Real);
    }

    [Fact]
    public void Signal_stays_while_one_switcher_still_sees_it()
    {
        Settled();
        _w.Report(Left, Dock, true);
        _w.Report(Right, Dock, true);
        _clock.Advance(3000);
        _changes.Clear();

        _w.Report(Left, Dock, false);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.True(_w.HasSignal(Dock));
    }

    [Fact]
    public void The_report_burst_when_a_switcher_comes_online_is_its_starting_state()
    {
        // The program restarting with the laptop already docked must not count as docking.
        _w.SwitcherOnline(Left, true);
        _w.Report(Left, Dock, true);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.True(_w.HasSignal(Dock));                        // still shown on the panel
        Assert.Contains((Dock, true, false), _changes);         // as a starting-state change
    }

    [Fact]
    public void Changes_after_the_starting_window_count()
    {
        _w.SwitcherOnline(Left, true);
        _w.Report(Left, Dock, false);
        _clock.Advance(5000);

        _w.Report(Left, Dock, true);
        _clock.Advance(3000);

        Assert.Equal(new[] { (Dock, true) }, Real);
    }

    [Fact]
    public void A_switcher_going_offline_is_not_an_undock()
    {
        Settled();
        _w.Report(Left, Dock, true);
        _clock.Advance(3000);
        _changes.Clear();

        _w.SwitcherOnline(Left, false);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.False(_w.HasSignal(Dock));                       // nothing online sees it now
    }

    [Fact]
    public void Going_offline_cancels_a_pending_dock()
    {
        Settled();
        _w.Report(Left, Dock, true);
        _clock.Advance(1000);
        _w.SwitcherOnline(Left, false);
        _clock.Advance(60000);

        Assert.Empty(Real);
    }

    [Fact]
    public void Reports_from_an_offline_switcher_are_ignored()
    {
        Settled();
        _w.SwitcherOnline(Right, false);
        _w.Report(Right, Dock, true);
        _clock.Advance(60000);

        Assert.Empty(Real);
        Assert.False(_w.HasSignal(Dock));
    }

    [Fact]
    public void Inputs_are_tracked_separately()
    {
        Settled();
        _w.Report(Left, 1, true);
        _w.Report(Left, Dock, true);
        _clock.Advance(3000);

        Assert.Equal(new[] { (1, true), (Dock, true) }, Real.OrderBy(c => c.input));
    }

    /// <summary>A clock that only moves when told to.</summary>
    private sealed class FakeClock : ITimers
    {
        private long _now;
        private readonly List<Timer> _timers = new List<Timer>();

        public IDisposable After(int milliseconds, Action action)
        {
            var t = new Timer { Due = _now + milliseconds, Action = action };
            _timers.Add(t);
            return t;
        }

        public void Advance(long ms)
        {
            long end = _now + ms;
            while (true)
            {
                var next = _timers.Where(t => !t.Cancelled && t.Due <= end).OrderBy(t => t.Due).FirstOrDefault();
                if (next == null) break;
                _now = next.Due;
                _timers.Remove(next);
                next.Action();
            }
            _now = end;
        }

        private sealed class Timer : IDisposable
        {
            public long Due;
            public Action Action;
            public bool Cancelled;
            public void Dispose() => Cancelled = true;
        }
    }
}
