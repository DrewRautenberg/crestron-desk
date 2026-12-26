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
        private DeskRouter _router;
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
                _router = new DeskRouter(Sources, _switcher, _leftVideo, _rightVideo);

                // Start talking to the switchers only once the router exists to handle what they report.
                _switcher?.Initialize();
                _leftVideo.Register();
                _rightVideo.Register();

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
                _router.FollowUsb();
                UpdateSourceFeedback();
            };
            _switcher.OnlineChanged += online => SetBool(Joins.SwitcherOnline, online);
            _switcher.StatusChanged += text => SetString(Joins.StatusText, text);
            _switcher.FirmwareChanged += version => SetString(Joins.FirmwareVersion, version);
        }

        private HdmiSwitcher SetUpVideo(string name, uint ipId, string address, uint onlineJoin, uint inputJoin)
        {
            var video = new HdmiSwitcher(name, ipId, address, this);
            video.OnlineChanged += online =>
            {
                SetBool(onlineJoin, online);
                // Catch up with the USB switcher if it changed while this one was offline.
                if (online)
                    _router.FollowUsb();
                UpdateSourceFeedback();
            };
            video.InputChanged += input =>
            {
                SetUShort(inputJoin, (ushort)input);
                UpdateSourceFeedback();
            };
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
            if (Joins.TrySource(join, Sources.Length, out int source))
                _router.SelectSource(source);
            else if (join == Joins.None)
                _router.SelectNone();
            else if (join == Joins.Refresh)
                _switcher?.Refresh();
            else if (Joins.TryManualVideo(join, Joins.LeftVideoSelectBase, Joins.LeftVideoNone, out int left))
                _leftVideo?.SelectInput(left);
            else if (Joins.TryManualVideo(join, Joins.RightVideoSelectBase, Joins.RightVideoNone, out int right))
                _rightVideo?.SelectInput(right);
        }

        /// <summary>Send everything the panels show, for when one comes online after the switchers did.</summary>
        private void PushAllToPanel()
        {
            SetUShort(Joins.SourceCount, (ushort)Sources.Length);
            for (int i = 0; i < Sources.Length; i++)
                SetString(Joins.SourceNameBase + (uint)i, Sources[i].Name);
            for (int n = 1; n <= Joins.VideoInputCount; n++)
                SetString(Joins.HdmiInputNameBase + (uint)(n - 1), _router.FindSourceByHdmi(n)?.Name ?? "");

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

        /// <summary>Light the source buttons and None from the router's view of what is routed.</summary>
        private void UpdateSourceFeedback()
        {
            SetUShort(Joins.CurrentUsbInput, (ushort)(_switcher?.CurrentInput ?? 0));
            for (int n = 1; n <= Sources.Length; n++)
                SetBool(Joins.SourceFeedbackBase + (uint)(n - 1), _router.IsSourceSelected(n));
            SetBool(Joins.NoneFeedback, _router.IsNoneSelected);
        }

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
                _router.SelectNone();
            else if (number >= 1 && number <= Sources.Length)
                _router.SelectSource(number);
            else
                CrestronConsole.ConsoleCommandResponse("Usage: desksource <0-{0}> (0 = none)", Sources.Length);
        }

        private void OnProgramStatus(eProgramStatusEventType status)
        {
            if (status == eProgramStatusEventType.Stopping)
                _switcher?.Dispose();
        }
    }
}
