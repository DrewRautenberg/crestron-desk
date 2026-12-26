using System;
using System.Collections.Generic;
using Crestron.SimplSharp;
using Crestron.SimplSharpPro;
using Crestron.SimplSharpPro.CrestronThread;
using Crestron.SimplSharpPro.DeviceSupport;
using Crestron.SimplSharpPro.UI;

namespace Desk
{
    public class ControlSystem : CrestronControlSystem
    {
        // ---- Site settings: change these to match your hardware ----
        private const int SwitcherComPort = 1;      // processor COM port the Extron is wired to (RMC4: COM 1)
        private const int UsbInputCount = 2;       // SW2 USB = 2, SW4 USB = 4
        private const uint PanelIpId = 0x03;        // TSW-1070; must match the IP table entry on the processor
        private const uint XpanelIpId = 0x04;       // web XPanel; must match XPANEL_IP_ID in ui/src/xpanel.js

        // HD-MD4X1-4K-E video switchers, one per monitor. Set each switcher's IP-ID to match.
        private const uint LeftVideoIpId = 0x05;
        private const string LeftVideoAddress = "10.3.3.8";    // sw01
        private const uint RightVideoIpId = 0x06;
        private const string RightVideoAddress = "10.3.3.9";   // sw02

        // The computers on the desk: which Extron USB input and which HDMI input (on both
        // video switchers) each one is plugged into. One panel button per source, at most 4.
        private static readonly Source[] Sources =
        {
            new Source("Desktop", usbInput: 1, hdmiInput: 1),
            new Source("Laptop dock", usbInput: 2, hdmiInput: 2),
        };
        // ------------------------------------------------------------

        private ExtronSwUsb _switcher;
        private HdmiSwitcher _leftVideo;
        private HdmiSwitcher _rightVideo;
        private readonly List<BasicTriList> _panels = new List<BasicTriList>();

        public ControlSystem() : base()
        {
            try
            {
                Thread.MaxNumberOfUserThreads = 20;
                CrestronEnvironment.ProgramStatusEventHandler += OnProgramStatus;
            }
            catch (Exception e)
            {
                ErrorLog.Error("Error in ControlSystem constructor: {0}", e.Message);
            }
        }

        public override void InitializeSystem()
        {
            try
            {
                SetUpSwitcher();
                _leftVideo = SetUpVideo("Left monitor switcher", LeftVideoIpId, LeftVideoAddress, Joins.LeftVideoOnline, Joins.LeftVideoInput);
                _rightVideo = SetUpVideo("Right monitor switcher", RightVideoIpId, RightVideoAddress, Joins.RightVideoOnline, Joins.RightVideoInput);

                // TSW-1070 running the CH5 project. Swap the class for another model, e.g. Tsw770, Ts1070.
                SetUpPanel(new Tsw1070(PanelIpId, this));
                // The same CH5 project opened in a browser from the processor.
                SetUpPanel(new XpanelForHtml5(XpanelIpId, this));

                CrestronConsole.AddNewConsoleCommand(ConsoleSelect, "usbselect", "Select an Extron USB input (the monitors follow): usbselect <0-4>", ConsoleAccessLevelEnum.AccessOperator);
                CrestronConsole.AddNewConsoleCommand(ConsoleSource, "desksource", "Switch USB and both monitors to a source, or 0 for none: desksource <0-" + Sources.Length + ">", ConsoleAccessLevelEnum.AccessOperator);
            }
            catch (Exception e)
            {
                ErrorLog.Error("Error in InitializeSystem: {0}", e.Message);
            }
        }

        private void SetUpSwitcher()
        {
            if (!SupportsComPort || NumberOfComPorts < SwitcherComPort)
            {
                ErrorLog.Error("This processor has no COM port {0}", SwitcherComPort);
                return;
            }

            _switcher = new ExtronSwUsb(ComPorts[SwitcherComPort], UsbInputCount);
            // The monitors follow the USB switcher, so its front-panel buttons switch video too.
            _switcher.InputChanged += usb =>
            {
                RouteVideoFor(usb);
                UpdateSourceFeedback();
            };
            _switcher.OnlineChanged += online => SetBool(Joins.SwitcherOnline, online);
            _switcher.StatusChanged += text => SetString(Joins.StatusText, text);
            _switcher.FirmwareChanged += version => SetString(Joins.FirmwareVersion, version);
            _switcher.Initialize();
        }

        private HdmiSwitcher SetUpVideo(string name, uint ipId, string address, uint onlineJoin, uint inputJoin)
        {
            var video = new HdmiSwitcher(name, ipId, address, this);
            video.OnlineChanged += online =>
            {
                SetBool(onlineJoin, online);
                // Catch up with the USB switcher if it changed while this one was offline.
                if (online && _switcher != null)
                    RouteVideoFor(_switcher.CurrentInput);   // does nothing until the Extron has replied
                UpdateSourceFeedback();
            };
            video.InputChanged += input =>
            {
                SetUShort(inputJoin, (ushort)input);
                UpdateSourceFeedback();
            };
            video.Register();
            return video;
        }

        private void SetUpPanel(BasicTriList panel)
        {
            panel.SigChange += OnPanelSigChange;
            panel.OnlineStatusChange += OnPanelOnline;

            if (panel.Register() != eDeviceRegistrationUnRegistrationResponse.Success)
                ErrorLog.Error("Panel at IP-ID {0:X2} did not register: {1}", panel.ID, panel.RegistrationFailureReason);
            else
                _panels.Add(panel);
        }

        /// <summary>Send the USB and both monitors to a source (1-based).</summary>
        private void SelectSource(int number)
        {
            if (number < 1 || number > Sources.Length)
                return;
            var source = Sources[number - 1];
            RouteVideo(source.HdmiInput);
            _switcher?.SelectInput(source.UsbInput);
        }

        /// <summary>Unroute the USB and both monitors.</summary>
        private void SelectNone()
        {
            RouteVideo(0);
            _switcher?.SelectInput(0);
        }

        private void RouteVideo(int hdmiInput)
        {
            _leftVideo?.SelectInput(hdmiInput);
            _rightVideo?.SelectInput(hdmiInput);
        }

        /// <summary>Make the monitors match the USB switcher's input.</summary>
        private void RouteVideoFor(int usbInput)
        {
            if (_switcher == null || !_switcher.InputKnown)
                return;     // not heard from the Extron yet: its input is only a default
            if (usbInput == 0)
            {
                RouteVideo(0);
                return;
            }
            var source = FindSourceByUsb(usbInput);
            if (source != null)
                RouteVideo(source.HdmiInput);
            // an input no source uses: leave the monitors alone
        }

        private static Source FindSourceByHdmi(int hdmiInput)
        {
            foreach (var source in Sources)
                if (source.HdmiInput == hdmiInput)
                    return source;
            return null;
        }

        private static Source FindSourceByUsb(int usbInput)
        {
            foreach (var source in Sources)
                if (source.UsbInput == usbInput)
                    return source;
            return null;
        }

        private void OnPanelOnline(GenericBase device, OnlineOfflineEventArgs args)
        {
            if (args.DeviceOnLine)
                PushAllToPanel();
        }

        private void OnPanelSigChange(BasicTriList device, SigEventArgs args)
        {
            // Act on the press, not the release.
            if (args.Sig.Type != eSigType.Bool || !args.Sig.BoolValue)
                return;

            uint join = args.Sig.Number;
            if (join >= Joins.SourceSelectBase && join < Joins.SourceSelectBase + Sources.Length)
                SelectSource((int)(join - Joins.SourceSelectBase + 1));
            else if (join == Joins.None)
                SelectNone();
            else if (join == Joins.Refresh)
                _switcher?.Refresh();
            else if (ManualVideoInput(join, Joins.LeftVideoSelectBase, Joins.LeftVideoNone, out int left))
                _leftVideo?.SelectInput(left);
            else if (ManualVideoInput(join, Joins.RightVideoSelectBase, Joins.RightVideoNone, out int right))
                _rightVideo?.SelectInput(right);
        }

        /// <summary>Is this join a manual video button? Gives the HDMI input it asks for (0 = none).</summary>
        private static bool ManualVideoInput(uint join, uint selectBase, uint noneJoin, out int input)
        {
            input = 0;
            if (join == noneJoin)
                return true;
            if (join < selectBase || join >= selectBase + Joins.VideoInputCount)
                return false;
            input = (int)(join - selectBase + 1);
            return true;
        }

        /// <summary>Send everything the panels show, for when one comes online after the switchers did.</summary>
        private void PushAllToPanel()
        {
            SetUShort(Joins.SourceCount, (ushort)Sources.Length);
            for (int i = 0; i < Sources.Length; i++)
                SetString(Joins.SourceNameBase + (uint)i, Sources[i].Name);
            for (int n = 1; n <= Joins.VideoInputCount; n++)
                SetString(Joins.HdmiInputNameBase + (uint)(n - 1), FindSourceByHdmi(n)?.Name ?? "");

            PushVideo(_leftVideo, Joins.LeftVideoOnline, Joins.LeftVideoInput);
            PushVideo(_rightVideo, Joins.RightVideoOnline, Joins.RightVideoInput);
            UpdateSourceFeedback();

            if (_switcher == null)
            {
                SetString(Joins.StatusText, "No COM port for the USB switcher");
                return;
            }
            SetUShort(Joins.CurrentUsbInput, (ushort)_switcher.CurrentInput);
            SetBool(Joins.SwitcherOnline, _switcher.IsOnline);
            SetString(Joins.FirmwareVersion, _switcher.FirmwareVersion);
            SetString(Joins.StatusText, _switcher.IsOnline ? "Switcher online" : "Waiting for switcher...");
        }

        private void PushVideo(HdmiSwitcher video, uint onlineJoin, uint inputJoin)
        {
            SetBool(onlineJoin, video != null && video.IsOnline);
            SetUShort(inputJoin, (ushort)(video?.CurrentInput ?? 0));
        }

        /// <summary>
        /// A source button (or None) is lit when the USB is on it and every monitor switcher that is
        /// online shows it. An offline video switcher doesn't keep a source from showing.
        /// </summary>
        private void UpdateSourceFeedback()
        {
            int usb = _switcher?.CurrentInput ?? 0;
            SetUShort(Joins.CurrentUsbInput, (ushort)usb);
            for (int i = 0; i < Sources.Length; i++)
            {
                var source = Sources[i];
                bool selected = usb == source.UsbInput
                    && ShowsInput(_leftVideo, source.HdmiInput)
                    && ShowsInput(_rightVideo, source.HdmiInput);
                SetBool(Joins.SourceFeedbackBase + (uint)i, selected);
            }
            bool none = _switcher != null && _switcher.InputKnown && usb == 0
                && ShowsInput(_leftVideo, 0) && ShowsInput(_rightVideo, 0);
            SetBool(Joins.NoneFeedback, none);
        }

        private static bool ShowsInput(HdmiSwitcher video, int hdmiInput) =>
            video == null || !video.IsOnline || video.CurrentInput == hdmiInput;

        private void SetBool(uint join, bool value)
        {
            foreach (var panel in _panels) panel.BooleanInput[join].BoolValue = value;
        }

        private void SetUShort(uint join, ushort value)
        {
            foreach (var panel in _panels) panel.UShortInput[join].UShortValue = value;
        }

        private void SetString(uint join, string value)
        {
            foreach (var panel in _panels) panel.StringInput[join].StringValue = value ?? "";
        }

        private void ConsoleSelect(string args)
        {
            if (_switcher != null && int.TryParse(args.Trim(), out int input))
                _switcher.SelectInput(input);
            else
                CrestronConsole.ConsoleCommandResponse("Usage: usbselect <0-{0}>", UsbInputCount);
        }

        private void ConsoleSource(string args)
        {
            if (int.TryParse(args.Trim(), out int number) && number == 0)
                SelectNone();
            else if (number >= 1 && number <= Sources.Length)
                SelectSource(number);
            else
                CrestronConsole.ConsoleCommandResponse("Usage: desksource <0-{0}> (0 = none)", Sources.Length);
        }

        private void OnProgramStatus(eProgramStatusEventType status)
        {
            if (status == eProgramStatusEventType.Stopping)
                _switcher?.Dispose();
        }

        private sealed class Source
        {
            public string Name { get; }
            public int UsbInput { get; }
            public int HdmiInput { get; }

            public Source(string name, int usbInput, int hdmiInput)
            {
                Name = name;
                UsbInput = usbInput;
                HdmiInput = hdmiInput;
            }
        }
    }
}
