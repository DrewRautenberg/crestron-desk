using System.Collections.Generic;
using Desk;
using Xunit;

public class DeskRouterTests
{
    // Same wiring as the desk: desktop on USB 1 / HDMI 1, laptop dock on USB 2 / HDMI 2.
    private static readonly Source[] Sources =
    {
        new Source("Desktop", usbInput: 1, hdmiInput: 1),
        new Source("Laptop dock", usbInput: 2, hdmiInput: 2),
    };

    private readonly FakeUsb _usb = new FakeUsb();
    private readonly FakeVideo _left = new FakeVideo();
    private readonly FakeVideo _right = new FakeVideo();
    private DeskRouter Router() => new DeskRouter(Sources, _usb, _left, _right);

    // ---- Selecting ----

    [Fact]
    public void Selecting_a_source_switches_usb_and_both_monitors()
    {
        Router().SelectSource(2);

        Assert.Equal(new[] { 2 }, _usb.Selected);
        Assert.Equal(new[] { 2 }, _left.Selected);
        Assert.Equal(new[] { 2 }, _right.Selected);
    }

    [Fact]
    public void Each_source_uses_its_own_usb_and_hdmi_inputs()
    {
        var sources = new[] { new Source("A", usbInput: 3, hdmiInput: 4) };
        new DeskRouter(sources, _usb, _left, _right).SelectSource(1);

        Assert.Equal(new[] { 3 }, _usb.Selected);
        Assert.Equal(new[] { 4 }, _left.Selected);
        Assert.Equal(new[] { 4 }, _right.Selected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(-1)]
    public void Selecting_a_source_that_does_not_exist_does_nothing(int number)
    {
        Router().SelectSource(number);

        Assert.Empty(_usb.Selected);
        Assert.Empty(_left.Selected);
        Assert.Empty(_right.Selected);
    }

    [Fact]
    public void None_unroutes_usb_and_both_monitors()
    {
        Router().SelectNone();

        Assert.Equal(new[] { 0 }, _usb.Selected);
        Assert.Equal(new[] { 0 }, _left.Selected);
        Assert.Equal(new[] { 0 }, _right.Selected);
    }

    [Fact]
    public void Missing_switchers_are_skipped()
    {
        var router = new DeskRouter(Sources, null, _left, null);

        router.SelectSource(1);
        router.SelectNone();
        router.FollowUsb();

        Assert.Equal(new[] { 1, 0 }, _left.Selected);
        Assert.False(router.IsSourceSelected(1));
        Assert.False(router.IsNoneSelected);
    }

    // ---- Following the USB switcher ----

    [Fact]
    public void Monitors_follow_a_usb_change()
    {
        _usb.Report(2);   // e.g. someone pressed input 2 on the Extron's front panel
        Router().FollowUsb();

        Assert.Equal(new[] { 2 }, _left.Selected);
        Assert.Equal(new[] { 2 }, _right.Selected);
        Assert.Empty(_usb.Selected);   // following never sends anything back to the USB switcher
    }

    [Fact]
    public void Monitors_follow_the_usb_to_none()
    {
        _usb.Report(0);
        Router().FollowUsb();

        Assert.Equal(new[] { 0 }, _left.Selected);
        Assert.Equal(new[] { 0 }, _right.Selected);
    }

    [Fact]
    public void Monitors_stay_put_until_the_usb_switcher_has_reported()
    {
        // At startup CurrentInput is a default 0, not a real reading: blanking the monitors would be wrong.
        Router().FollowUsb();

        Assert.Empty(_left.Selected);
        Assert.Empty(_right.Selected);
    }

    [Fact]
    public void Monitors_stay_put_on_a_usb_input_no_source_uses()
    {
        _usb.Report(3);
        Router().FollowUsb();

        Assert.Empty(_left.Selected);
        Assert.Empty(_right.Selected);
    }

    [Fact]
    public void A_monitor_that_comes_online_catches_up_with_the_usb()
    {
        _right.IsOnline = false;
        _usb.Report(2);
        var router = Router();

        _right.IsOnline = true;   // the program calls FollowUsb when a video switcher comes online
        router.FollowUsb();

        Assert.Equal(new[] { 2 }, _right.Selected);
    }

    // ---- Feedback ----

    [Fact]
    public void A_source_is_selected_when_usb_and_both_monitors_are_on_it()
    {
        _usb.Report(1);
        _left.Show(1);
        _right.Show(1);
        var router = Router();

        Assert.True(router.IsSourceSelected(1));
        Assert.False(router.IsSourceSelected(2));
        Assert.False(router.IsNoneSelected);
    }

    [Fact]
    public void A_source_is_not_selected_when_a_monitor_shows_something_else()
    {
        _usb.Report(1);
        _left.Show(1);
        _right.Show(2);   // a manual route on the right monitor

        Assert.False(Router().IsSourceSelected(1));
        Assert.False(Router().IsSourceSelected(2));
    }

    [Fact]
    public void An_offline_monitor_does_not_keep_a_source_from_showing()
    {
        _usb.Report(1);
        _left.Show(1);
        _right.IsOnline = false;
        _right.Show(2);   // stale: it's offline

        Assert.True(Router().IsSourceSelected(1));
    }

    [Fact]
    public void Usb_alone_decides_when_both_monitors_are_offline()
    {
        _usb.Report(2);
        _left.IsOnline = false;
        _right.IsOnline = false;

        Assert.True(Router().IsSourceSelected(2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void A_source_that_does_not_exist_is_never_selected(int number)
    {
        _usb.Report(1);
        Assert.False(Router().IsSourceSelected(number));
    }

    [Fact]
    public void None_is_selected_when_nothing_is_routed()
    {
        _usb.Report(0);
        _left.Show(0);
        _right.Show(0);

        Assert.True(Router().IsNoneSelected);
        Assert.False(Router().IsSourceSelected(1));
    }

    [Fact]
    public void None_is_not_selected_before_the_usb_switcher_has_reported()
    {
        _left.Show(0);
        _right.Show(0);

        Assert.False(Router().IsNoneSelected);
    }

    [Fact]
    public void None_is_not_selected_while_a_monitor_shows_a_computer()
    {
        _usb.Report(0);
        _left.Show(0);
        _right.Show(1);

        Assert.False(Router().IsNoneSelected);
    }

    // ---- Lookups ----

    [Fact]
    public void Finds_sources_by_input()
    {
        var router = Router();

        Assert.Equal("Laptop dock", router.FindSourceByUsb(2)?.Name);
        Assert.Equal("Desktop", router.FindSourceByHdmi(1)?.Name);
        Assert.Null(router.FindSourceByHdmi(3));   // shown as "HDMI 3" on the panel
        Assert.Null(router.FindSourceByUsb(0));
    }

    // ---- Fakes ----

    private sealed class FakeUsb : IUsbSwitch
    {
        public int CurrentInput { get; private set; }
        public bool InputKnown { get; private set; }
        public List<int> Selected { get; } = new List<int>();

        public void SelectInput(int input) => Selected.Add(input);

        /// <summary>The switcher reports its input, as on a poll reply or a front-panel press.</summary>
        public void Report(int input)
        {
            CurrentInput = input;
            InputKnown = true;
        }
    }

    private sealed class FakeVideo : IVideoSwitch
    {
        public int CurrentInput { get; private set; }
        public bool IsOnline { get; set; } = true;
        public List<int> Selected { get; } = new List<int>();

        public void SelectInput(int input) => Selected.Add(input);

        /// <summary>The switcher reports what it's routing.</summary>
        public void Show(int input) => CurrentInput = input;
    }
}
