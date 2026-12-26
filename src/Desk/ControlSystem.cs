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
        private static readonly string[] InputNames = { "Computer 1", "Computer 2", "Input 3", "Input 4" };
        // ------------------------------------------------------------

        private ExtronSwUsb _switcher;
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
                // TSW-1070 running the CH5 project. Swap the class for another model, e.g. Tsw770, Ts1070.
                SetUpPanel(new Tsw1070(PanelIpId, this));
                // The same CH5 project opened in a browser from the processor.
                SetUpPanel(new XpanelForHtml5(XpanelIpId, this));
                CrestronConsole.AddNewConsoleCommand(ConsoleSelect, "usbselect", "Select an Extron USB input: usbselect <0-4>", ConsoleAccessLevelEnum.AccessOperator);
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
            _switcher.InputChanged += UpdateInputFeedback;
            _switcher.OnlineChanged += online => SetBool(Joins.SwitcherOnline, online);
            _switcher.StatusChanged += text => SetString(Joins.StatusText, text);
            _switcher.FirmwareChanged += version => SetString(Joins.FirmwareVersion, version);
            _switcher.Initialize();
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
            if (args.Sig.Type != eSigType.Bool || !args.Sig.BoolValue || _switcher == null)
                return;

            uint join = args.Sig.Number;
            if (join >= Joins.InputSelectBase && join < Joins.InputSelectBase + UsbInputCount)
                _switcher.SelectInput((int)(join - Joins.InputSelectBase + 1));
            else if (join == Joins.Disconnect)
                _switcher.SelectInput(0);
            else if (join == Joins.Refresh)
                _switcher.Refresh();
        }

        /// <summary>Send everything the panels show, for when one comes online after the switcher did.</summary>
        private void PushAllToPanel()
        {
            SetUShort(Joins.InputCount, UsbInputCount);
            for (int i = 0; i < UsbInputCount; i++)
                SetString(Joins.InputNameBase + (uint)i, InputNames[i]);

            if (_switcher == null)
            {
                SetString(Joins.StatusText, "No COM port for the switcher");
                return;
            }
            UpdateInputFeedback(_switcher.CurrentInput);
            SetBool(Joins.SwitcherOnline, _switcher.IsOnline);
            SetString(Joins.FirmwareVersion, _switcher.FirmwareVersion);
            SetString(Joins.StatusText, _switcher.IsOnline ? "Switcher online" : "Waiting for switcher...");
        }

        private void UpdateInputFeedback(int current)
        {
            for (int i = 1; i <= UsbInputCount; i++)
                SetBool(Joins.InputFeedbackBase + (uint)(i - 1), i == current);
            SetUShort(Joins.CurrentInput, (ushort)current);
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

        private void OnProgramStatus(eProgramStatusEventType status)
        {
            if (status == eProgramStatusEventType.Stopping)
                _switcher?.Dispose();
        }
    }
}
