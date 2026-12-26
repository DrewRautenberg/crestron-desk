using System;
using Crestron.SimplSharp;
using Crestron.SimplSharpPro;

namespace Desk
{
    /// <summary>
    /// Drives an Extron SW USB series switcher (SW2 USB / SW4 USB / SW4 USB Plus) on a processor COM port.
    ///   Select input:  "X!"  ->  "ChnX"
    ///   Query input:   "I"   ->  "ChnX InACT... OutACT..."
    ///   Firmware:      "Q"   ->  "n.nn"
    /// Commands need no terminator. 0! disconnects all inputs.
    /// </summary>
    public sealed class ExtronSwUsb : IUsbSwitch, IDisposable
    {
        private const long PollIntervalMs = 15000;
        private const long OfflineAfterMs = 40000;

        private readonly ComPort _port;
        private readonly ExtronSisParser _parser = new ExtronSisParser();
        private readonly object _lock = new object();
        private CTimer _pollTimer;
        private DateTime _lastRx = DateTime.MinValue;
        private bool _online;

        public int InputCount { get; }
        public int CurrentInput { get; private set; }
        /// <summary>True once the switcher has reported its input; until then CurrentInput is only a default.</summary>
        public bool InputKnown { get; private set; }
        public string FirmwareVersion { get; private set; } = "";
        public bool IsOnline => _online;

        /// <summary>The selected input changed (0 = none).</summary>
        public event Action<int> InputChanged;
        /// <summary>Communication was gained or lost.</summary>
        public event Action<bool> OnlineChanged;
        /// <summary>A human-readable status line, for the panel and the console.</summary>
        public event Action<string> StatusChanged;
        public event Action<string> FirmwareChanged;

        public ExtronSwUsb(ComPort port, int inputCount)
        {
            if (inputCount < 1 || inputCount > 4)
                throw new ArgumentOutOfRangeException(nameof(inputCount), "SW USB switchers have 2 or 4 inputs.");
            _port = port ?? throw new ArgumentNullException(nameof(port));
            InputCount = inputCount;
        }

        /// <summary>Register and configure the port, then start polling. Returns false if the port can't be used.</summary>
        public bool Initialize()
        {
            if (_port.Register() != eDeviceRegistrationUnRegistrationResponse.Success)
            {
                ErrorLog.Error("ExtronSwUsb: could not register COM port {0}: {1}", _port.ID, _port.DeviceRegistrationFailureReason);
                return false;
            }

            // Extron SIS default: 9600 baud, 8 data bits, no parity, 1 stop bit, no flow control.
            _port.SetComPortSpec(
                ComPort.eComBaudRates.ComspecBaudRate9600,
                ComPort.eComDataBits.ComspecDataBits8,
                ComPort.eComParityType.ComspecParityNone,
                ComPort.eComStopBits.ComspecStopBits1,
                ComPort.eComProtocolType.ComspecProtocolRS232,
                ComPort.eComHardwareHandshakeType.ComspecHardwareHandshakeNone,
                ComPort.eComSoftwareHandshakeType.ComspecSoftwareHandshakeNone,
                false);

            _port.SerialDataReceived += OnSerialDataReceived;

            _pollTimer = new CTimer(_ => Poll(), null, 1000, PollIntervalMs);
            Status("Connecting...");
            return true;
        }

        /// <summary>Switch to an input (1..InputCount), or 0 to disconnect all.</summary>
        public void SelectInput(int input)
        {
            if (input < 0 || input > InputCount)
            {
                Status($"Input {input} is out of range");
                return;
            }
            Send(input + "!");
        }

        public void Refresh()
        {
            Send("I");
            Send("Q");
        }

        private void Poll()
        {
            Send("I");

            bool lost;
            lock (_lock)
                lost = _online && (DateTime.Now - _lastRx).TotalMilliseconds > OfflineAfterMs;
            if (lost)
                SetOnline(false);
        }

        private void Send(string command)
        {
            try
            {
                _port.Send(command);
            }
            catch (Exception e)
            {
                ErrorLog.Error("ExtronSwUsb: send '{0}' failed: {1}", command, e.Message);
            }
        }

        private void OnSerialDataReceived(ComPort port, ComPortSerialDataEventArgs args)
        {
            System.Collections.Generic.IList<SisResponse> responses;
            lock (_lock)
            {
                _lastRx = DateTime.Now;
                responses = _parser.Feed(args.SerialData);
            }

            if (!_online)
            {
                SetOnline(true);
                Send("Q"); // learn the firmware version once we can talk
            }

            foreach (SisResponse r in responses)
                Handle(r);
        }

        private void Handle(SisResponse r)
        {
            switch (r.Kind)
            {
                case SisResponseKind.InputSelected:
                    if (!InputKnown || r.Value != CurrentInput)
                    {
                        InputKnown = true;
                        CurrentInput = r.Value;
                        InputChanged?.Invoke(CurrentInput);
                    }
                    Status(CurrentInput == 0 ? "No input selected" : $"Input {CurrentInput} selected");
                    break;

                case SisResponseKind.Error:
                    Status("Switcher error: " + ExtronSisParser.DescribeError(r.Value));
                    break;

                case SisResponseKind.FirmwareVersion:
                    FirmwareVersion = r.Text;
                    FirmwareChanged?.Invoke(FirmwareVersion);
                    break;

                case SisResponseKind.PowerUpBanner:
                    Status("Switcher restarted");
                    Send("I");
                    break;

                default:
                    CrestronConsole.PrintLine("ExtronSwUsb: unhandled \"{0}\"", r.Text);
                    break;
            }
        }

        private void SetOnline(bool online)
        {
            if (_online == online)
                return;
            _online = online;
            if (!online)
                _parser.Reset();
            OnlineChanged?.Invoke(online);
            Status(online ? "Switcher online" : "Switcher not responding - check the RS-232 cable");
        }

        private void Status(string text)
        {
            CrestronConsole.PrintLine("ExtronSwUsb: " + text);
            StatusChanged?.Invoke(text);
        }

        public void Dispose()
        {
            _pollTimer?.Stop();
            _pollTimer?.Dispose();
            _port.SerialDataReceived -= OnSerialDataReceived;
        }
    }
}
