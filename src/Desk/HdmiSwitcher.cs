using System;
using Crestron.SimplSharp;
using Crestron.SimplSharpPro;
using Crestron.SimplSharpPro.DM;

namespace Desk
{
    /// <summary>
    /// A Crestron HD-MD4X1-4K-E on the network: routes one of its four HDMI inputs to its output.
    /// The processor connects to the switcher at its IP address, using its IP-ID.
    /// </summary>
    public sealed class HdmiSwitcher : IVideoSwitch
    {
        private readonly HdMd4x14kE _device;
        private int _wantedInput = -1;  // last input asked for (0 = none, -1 = nothing yet); applied when it comes online

        public string Name { get; }
        public int CurrentInput { get; private set; }
        public bool IsOnline => _device.IsOnline;

        /// <summary>Raised with the routed input (0 = none) when the switcher reports a change.</summary>
        public event Action<int> InputChanged;
        public event Action<bool> OnlineChanged;
        /// <summary>Raised with (HDMI input, signal detected): for every input when it comes online, then on each change.</summary>
        public event Action<int, bool> SignalChanged;

        public HdmiSwitcher(string name, uint ipId, string address, CrestronControlSystem controlSystem)
        {
            Name = name;
            _device = new HdMd4x14kE(ipId, address, controlSystem);
            _device.OnlineStatusChange += OnOnlineChange;
            _device.DMOutputChange += OnOutputChange;
            _device.DMInputChange += OnInputChange;
        }

        public bool Register()
        {
            var result = _device.Register();
            if (result != eDeviceRegistrationUnRegistrationResponse.Success)
                ErrorLog.Error("{0} at IP-ID {1:X2} did not register: {2}", Name, _device.ID, result);
            return result == eDeviceRegistrationUnRegistrationResponse.Success;
        }

        /// <summary>Route an HDMI input (1-4) to the output, or 0 for none.</summary>
        public void SelectInput(int input)
        {
            if (input < 0 || input > _device.HdmiInputs.Count)
            {
                ErrorLog.Warn("{0}: no HDMI input {1}", Name, input);
                return;
            }
            _wantedInput = input;
            if (!_device.IsOnline)
                return;     // sent when it comes online

            _device.HdmiOutputs[1].VideoOut = input == 0 ? null : _device.HdmiInputs[(uint)input];
        }

        private void OnOnlineChange(GenericBase device, OnlineOfflineEventArgs args)
        {
            if (args.DeviceOnLine)
            {
                // Auto mode would switch inputs by itself when signals come and go.
                _device.AutoModeOff();
                if (_wantedInput >= 0)
                    SelectInput(_wantedInput);
                UpdateCurrentInput();
            }
            OnlineChanged?.Invoke(args.DeviceOnLine);

            if (args.DeviceOnLine)
                for (uint n = 1; n <= _device.HdmiInputs.Count; n++)
                    ReportSignal(n);
        }

        private void OnInputChange(Switch device, DMInputEventArgs args)
        {
            if (args.EventId == DMInputEventIds.VideoDetectedEventId)
                ReportSignal(args.Number);
        }

        private void ReportSignal(uint input)
        {
            var sig = _device.HdmiInputs[input].VideoDetectedFeedback;
            SignalChanged?.Invoke((int)input, sig != null && sig.BoolValue);
        }

        private void OnOutputChange(Switch device, DMOutputEventArgs args)
        {
            if (args.EventId == DMOutputEventIds.VideoOutEventId)
                UpdateCurrentInput();
        }

        private void UpdateCurrentInput()
        {
            var routed = _device.HdmiOutputs[1].VideoOutFeedback;
            int input = routed == null ? 0 : (int)routed.Number;
            if (input == CurrentInput)
                return;
            CurrentInput = input;
            InputChanged?.Invoke(input);
        }
    }
}
