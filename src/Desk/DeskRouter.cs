using System.Collections.Generic;

namespace Desk
{
    /// <summary>The USB switcher, as the router sees it.</summary>
    public interface IUsbSwitch
    {
        int CurrentInput { get; }
        /// <summary>True once the switcher has reported its input; until then CurrentInput is only a default.</summary>
        bool InputKnown { get; }
        void SelectInput(int input);
    }

    /// <summary>A monitor's video switcher, as the router sees it.</summary>
    public interface IVideoSwitch
    {
        int CurrentInput { get; }
        bool IsOnline { get; }
        void SelectInput(int input);
    }

    /// <summary>A computer on the desk: the Extron USB input and the HDMI input (on both video switchers) it uses.</summary>
    public sealed class Source
    {
        public string Name { get; }
        public int UsbInput { get; }
        public int HdmiInput { get; }
        /// <summary>Switch to this source when its video signal appears (a laptop docking), and away when it goes.</summary>
        public bool AutoSelect { get; }

        public Source(string name, int usbInput, int hdmiInput, bool autoSelect = false)
        {
            Name = name;
            UsbInput = usbInput;
            HdmiInput = hdmiInput;
            AutoSelect = autoSelect;
        }
    }

    /// <summary>
    /// Decides what the USB and video switchers should do. Has no Crestron dependencies, so it can be
    /// tested on any machine. Any switcher may be null (for example, no COM port).
    /// </summary>
    public sealed class DeskRouter
    {
        private readonly IReadOnlyList<Source> _sources;
        private readonly IUsbSwitch _usb;
        private readonly IVideoSwitch[] _videos;

        public DeskRouter(IReadOnlyList<Source> sources, IUsbSwitch usb, params IVideoSwitch[] videos)
        {
            _sources = sources;
            _usb = usb;
            _videos = videos ?? new IVideoSwitch[0];
        }

        public int SourceCount => _sources.Count;

        /// <summary>Follow the auto-select sources' signals (see OnSignal). On by default.</summary>
        public bool AutoSwitch { get; set; } = true;
        public Source GetSource(int number) => _sources[number - 1];

        /// <summary>Send the USB and every monitor to a source (1-based). Out of range does nothing.</summary>
        public void SelectSource(int number)
        {
            if (number < 1 || number > _sources.Count)
                return;
            var source = _sources[number - 1];
            RouteVideo(source.HdmiInput);
            _usb?.SelectInput(source.UsbInput);
        }

        /// <summary>Unroute the USB and every monitor.</summary>
        public void SelectNone()
        {
            RouteVideo(0);
            _usb?.SelectInput(0);
        }

        /// <summary>
        /// Make the monitors match the USB switcher's input. Call when the USB input changes and when a
        /// video switcher comes online. Does nothing until the USB switcher has reported its input.
        /// </summary>
        public void FollowUsb()
        {
            if (_usb == null || !_usb.InputKnown)
                return;
            if (_usb.CurrentInput == 0)
            {
                RouteVideo(0);
                return;
            }
            var source = FindSourceByUsb(_usb.CurrentInput);
            if (source != null)
                RouteVideo(source.HdmiInput);
            // an input no source uses: leave the monitors alone
        }

        /// <summary>
        /// Is a source (1-based) selected: the USB on it and every online monitor showing it?
        /// An offline monitor doesn't count against it.
        /// </summary>
        public bool IsSourceSelected(int number)
        {
            if (_usb == null || number < 1 || number > _sources.Count)
                return false;
            var source = _sources[number - 1];
            return _usb.CurrentInput == source.UsbInput && AllVideoShow(source.HdmiInput);
        }

        /// <summary>Is nothing routed: the USB known to be on no input, and every online monitor on none?</summary>
        public bool IsNoneSelected =>
            _usb != null && _usb.InputKnown && _usb.CurrentInput == 0 && AllVideoShow(0);

        /// <summary>
        /// A video signal settled on an HDMI input (after the debounce in SignalWatcher). If an auto-select
        /// source uses that input: signal arriving switches the desk to it, and signal leaving while the desk
        /// is on it switches back to the home source (the first one that isn't auto-select). Home is chosen
        /// even without signal of its own, since a sleeping desktop shows none and the keyboard wakes it.
        /// </summary>
        public void OnSignal(int hdmiInput, bool present)
        {
            if (!AutoSwitch)
                return;
            for (int n = 1; n <= _sources.Count; n++)
            {
                var source = _sources[n - 1];
                if (!source.AutoSelect || source.HdmiInput != hdmiInput)
                    continue;

                if (present)
                {
                    if (!IsSourceSelected(n))
                        SelectSource(n);
                }
                else if (_usb != null && _usb.InputKnown && _usb.CurrentInput == source.UsbInput)
                {
                    int home = HomeSource();
                    if (home > 0)
                        SelectSource(home);
                }
                return;
            }
        }

        /// <summary>The source to fall back to: the first that isn't auto-select (1-based), or 0 if none.</summary>
        public int HomeSource()
        {
            for (int n = 1; n <= _sources.Count; n++)
                if (!_sources[n - 1].AutoSelect)
                    return n;
            return 0;
        }

        public Source FindSourceByUsb(int usbInput) => Find(s => s.UsbInput == usbInput);
        public Source FindSourceByHdmi(int hdmiInput) => Find(s => s.HdmiInput == hdmiInput);

        private void RouteVideo(int hdmiInput)
        {
            foreach (var video in _videos)
                video?.SelectInput(hdmiInput);
        }

        private bool AllVideoShow(int hdmiInput)
        {
            foreach (var video in _videos)
                if (video != null && video.IsOnline && video.CurrentInput != hdmiInput)
                    return false;
            return true;
        }

        private Source Find(System.Func<Source, bool> match)
        {
            foreach (var source in _sources)
                if (match(source))
                    return source;
            return null;
        }
    }
}
