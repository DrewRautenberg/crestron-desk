using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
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
        // autoSelect: switch to it when its video signal appears (the laptop docks), and back to the
        // first other source when it goes. Can be turned off on the panel's settings page.
        private static readonly Source[] Sources =
        {
            new Source("Desktop", usbInput: 1, hdmiInput: 1),
            new Source("Laptop dock", usbInput: 2, hdmiInput: 2, autoSelect: true),
        };

        // Home Assistant, for the lighting page. Its token is not kept here: set it on the
        // processor with the hatoken console command, which saves it in the user folder.
        private const string HomeAssistantUrl = "http://10.3.1.10:8123";
        private const int HomeAssistantPollMs = 30000;   // how often to check which scene is on
        // One button per scene, at most 8.
        private static readonly Scene[] Scenes =
        {
            new Scene("Home", "scene.home"),
            new Scene("Away", "scene.away"),
            new Scene("Goodnight", "scene.goodnight"),
            new Scene("Chill", "scene.chill"),
            new Scene("Living area on", "scene.living_area_on"),
            new Scene("Living area off", "scene.living_area_off"),
        };
        // ------------------------------------------------------------

        private ExtronSwUsb _switcher;
        private HdmiSwitcher _leftVideo;
        private HdmiSwitcher _rightVideo;
        private DeskRouter _router;
        private SignalWatcher _signals;
        private HomeAssistant _homeAssistant;
        private CTimer _homeAssistantPoll;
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
                _signals = new SignalWatcher(2, new CrestronTimers());
                _leftVideo = SetUpVideo(0, "Left monitor switcher", LeftVideoIpId, LeftVideoAddress, Joins.LeftVideoOnline, Joins.LeftVideoInput);
                _rightVideo = SetUpVideo(1, "Right monitor switcher", RightVideoIpId, RightVideoAddress, Joins.RightVideoOnline, Joins.RightVideoInput);
                _router = new DeskRouter(Sources, _switcher, _leftVideo, _rightVideo) { AutoSwitch = LoadAutoSwitch() };
                _signals.SignalChanged += OnSignalChanged;

                // Start talking to the switchers only once the router exists to handle what they report.
                _switcher?.Initialize();
                _leftVideo.Register();
                _rightVideo.Register();

                ErrorLog.Notice("Desk settings folder: {0} ({1})", Path.GetDirectoryName(TokenPath),
                    System.IO.Directory.Exists(Path.GetDirectoryName(TokenPath)) ? "exists" : "missing");
                _homeAssistant = new HomeAssistant(HomeAssistantUrl, Scenes, LoadToken());
                _homeAssistant.Changed += PushLights;
                _homeAssistantPoll = new CTimer(_ => RefreshLights(), null, 0, HomeAssistantPollMs);

                // TSW-1070 running the CH5 project. Swap the class for another model, e.g. Tsw770, Ts1070.
                SetUpPanel(new Tsw1070(PanelIpId, this));
                // The same CH5 project opened in a browser from the processor.
                SetUpPanel(new XpanelForHtml5(XpanelIpId, this));

                // Help text must be at most 79 bytes, or the processor refuses the command.
                AddConsoleCommand(ConsoleSelect, "usbselect", "Select an Extron USB input (monitors follow): usbselect <0-4>", ConsoleAccessLevelEnum.AccessOperator);
                AddConsoleCommand(ConsoleSource, "desksource", "Switch USB and monitors to a source, 0 for none: desksource <0-" + Sources.Length + ">", ConsoleAccessLevelEnum.AccessOperator);
                AddConsoleCommand(ConsoleHaTest, "hatest", "Test the connection to Home Assistant: hatest", ConsoleAccessLevelEnum.AccessOperator);
                AddConsoleCommand(ConsoleToken, "hatoken", "Home Assistant token: hatoken <token> | reload | clear", ConsoleAccessLevelEnum.AccessAdministrator);
            }
            catch (Exception e)
            {
                ErrorLog.Error("Error in InitializeSystem: {0}", e.Message);
            }
        }

        /// <summary>Add a console command, logging a failure instead of stopping the commands after it.</summary>
        private static void AddConsoleCommand(SimplSharpProConsoleCmdFunction handler, string name, string help, ConsoleAccessLevelEnum access)
        {
            try
            {
                if (CrestronConsole.AddNewConsoleCommand(handler, name, help, access))
                    ErrorLog.Notice("Added console command {0}", name);
                else
                    ErrorLog.Error("The processor refused console command {0}", name);
            }
            catch (Exception e)
            {
                ErrorLog.Error("Could not add console command {0}: {1}", name, e.Message);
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

        private HdmiSwitcher SetUpVideo(int index, string name, uint ipId, string address, uint onlineJoin, uint inputJoin)
        {
            var video = new HdmiSwitcher(name, ipId, address, this);
            // Raised before the switcher reports its signals, so the watcher takes those as its starting state.
            video.OnlineChanged += online => _signals.SwitcherOnline(index, online);
            video.SignalChanged += (input, detected) => _signals.Report(index, input, detected);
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
            else if (join == Joins.AutoSwitchToggle)
                SetAutoSwitch(!_router.AutoSwitch);
            else if (Joins.TryScene(join, Scenes.Length, out int scene))
                ActivateScene(scene);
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

            SetUShort(Joins.SceneCount, (ushort)Scenes.Length);
            for (int i = 0; i < Scenes.Length; i++)
                SetString(Joins.SceneNameBase + (uint)i, Scenes[i].Name);
            PushLights();

            SetBool(Joins.AutoSwitchOn, _router.AutoSwitch);
            PushSignals();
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

        // ---- Switching on docking ----

        private void OnSignalChanged(int hdmiInput, bool present, bool real)
        {
            PushSignals();
            if (real)
            {
                _router.OnSignal(hdmiInput, present);
                UpdateSourceFeedback();
            }
        }

        /// <summary>Light each source's signal dot.</summary>
        private void PushSignals()
        {
            for (int n = 1; n <= Sources.Length; n++)
                SetBool(Joins.SourceSignalBase + (uint)(n - 1), _signals.HasSignal(Sources[n - 1].HdmiInput));
        }

        private void SetAutoSwitch(bool on)
        {
            _router.AutoSwitch = on;
            SetBool(Joins.AutoSwitchOn, on);
            SaveAutoSwitch(on);
        }

        // Settings are kept in files in the processor's user folder (/user, the same folder SFTP shows),
        // one per program slot, so they survive restarts and program loads.
        private static string UserFile(string name)
        {
            // Empty on 4-Series, where the program's own folder is the working directory.
            string root = Crestron.SimplSharp.CrestronIO.Directory.GetApplicationRootDirectory();
            return Path.Combine(string.IsNullOrEmpty(root) ? "/" : root, "user",
                $"desk-slot{InitialParametersClass.ApplicationNumber}-{name}.txt");
        }

        private static string SettingsPath => UserFile("autoswitch");

        private static bool LoadAutoSwitch()
        {
            try
            {
                return !File.Exists(SettingsPath) || File.ReadAllText(SettingsPath).Trim() != "off";
            }
            catch (Exception e)
            {
                ErrorLog.Warn("Could not read {0}: {1}", SettingsPath, e.Message);
                return true;
            }
        }

        private static void SaveAutoSwitch(bool on)
        {
            try
            {
                File.WriteAllText(SettingsPath, on ? "on" : "off");
            }
            catch (Exception e)
            {
                ErrorLog.Warn("Could not save {0}: {1}", SettingsPath, e.Message);
            }
        }

        // ---- Lighting scenes, through Home Assistant ----

        private void ActivateScene(int scene)
        {
            Task.Run(async () =>
            {
                try
                {
                    if (await _homeAssistant.ActivateSceneAsync(scene))
                        await _homeAssistant.RefreshAsync();
                }
                catch (Exception e)
                {
                    ErrorLog.Warn("Scene {0} failed: {1}", scene, e.Message);
                }
            });
        }

        private void RefreshLights()
        {
            Task.Run(async () =>
            {
                // A token file uploaded by SFTP is picked up here, without the console.
                if (_homeAssistant.Token == null)
                    _homeAssistant.Token = LoadToken();
                try { await _homeAssistant.RefreshAsync(); }
                catch (Exception e) { ErrorLog.Warn("Home Assistant check failed: {0}", e.Message); }
            });
        }

        private void PushLights()
        {
            if (_homeAssistant == null)
                return;
            SetBool(Joins.HomeAssistantOnline, _homeAssistant.IsOnline);
            SetString(Joins.HomeAssistantStatus, _homeAssistant.Status);
            SetUShort(Joins.ActiveScene, (ushort)_homeAssistant.ActiveScene);
        }

        // The token stays on the processor, in its own file; it is never shown on the panel or the console.
        private static string TokenPath => UserFile("hatoken");

        private static string LoadToken()
        {
            try
            {
                return File.Exists(TokenPath) ? File.ReadAllText(TokenPath).Trim() : null;
            }
            catch (Exception e)
            {
                ErrorLog.Warn("Could not read {0}: {1}", TokenPath, e.Message);
                return null;
            }
        }

        /// <summary>Tell a network block apart from an HTTP client problem: a plain TCP connect, then the real request.</summary>
        private void ConsoleHaTest(string args)
        {
            var uri = new Uri(HomeAssistantUrl);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (var tcp = new System.Net.Sockets.TcpClient())
                {
                    var connect = tcp.ConnectAsync(uri.Host, uri.Port);
                    bool done = connect.Wait(TimeSpan.FromSeconds(5));
                    CrestronConsole.ConsoleCommandResponse(done
                        ? "TCP {0}:{1}: connected in {2} ms\r\n"
                        : "TCP {0}:{1}: no answer in 5 s (blocked or dropped on the way)\r\n",
                        uri.Host, uri.Port, watch.ElapsedMilliseconds);
                }
            }
            catch (Exception e)
            {
                var inner = e is AggregateException a && a.InnerException != null ? a.InnerException : e;
                CrestronConsole.ConsoleCommandResponse("TCP {0}:{1}: failed after {2} ms: {3}\r\n", uri.Host, uri.Port, watch.ElapsedMilliseconds, inner.Message);
            }

            watch.Restart();
            Task.Run(() => _homeAssistant.RefreshAsync()).Wait(TimeSpan.FromSeconds(15));
            CrestronConsole.ConsoleCommandResponse("HTTP: {0} ({1} ms): {2}\r\n",
                _homeAssistant.IsOnline ? "ok" : "failed", watch.ElapsedMilliseconds, _homeAssistant.Status);
        }

        private void ConsoleToken(string args)
        {
            string arg = args.Trim();
            try
            {
                if (arg.Length == 0)
                {
                    CrestronConsole.ConsoleCommandResponse(_homeAssistant.Token == null ? "No token set" : "A token is set");
                    return;
                }
                if (arg.Equals("clear", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(TokenPath)) File.Delete(TokenPath);
                    _homeAssistant.Token = null;
                    CrestronConsole.ConsoleCommandResponse("Token cleared");
                }
                else if (arg.Equals("reload", StringComparison.OrdinalIgnoreCase))
                {
                    _homeAssistant.Token = LoadToken();
                    CrestronConsole.ConsoleCommandResponse(_homeAssistant.Token == null ? "No token in " + TokenPath : "Token loaded");
                }
                else
                {
                    File.WriteAllText(TokenPath, arg);
                    _homeAssistant.Token = arg;
                    CrestronConsole.ConsoleCommandResponse("Token saved");
                }
            }
            catch (Exception e)
            {
                CrestronConsole.ConsoleCommandResponse("Could not save the token: {0}", e.Message);
                return;
            }
            RefreshLights();
        }

        /// <summary>SignalWatcher's timers, on Crestron's CTimer.</summary>
        private sealed class CrestronTimers : ITimers
        {
            public IDisposable After(int milliseconds, Action action) => new TimerHandle(action, milliseconds);

            private sealed class TimerHandle : IDisposable
            {
                private readonly CTimer _timer;
                public TimerHandle(Action action, int ms) { _timer = new CTimer(_ => action(), ms); }
                public void Dispose() { _timer.Stop(); _timer.Dispose(); }
            }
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
            {
                _switcher?.Dispose();
                _homeAssistantPoll?.Stop();
                _homeAssistantPoll?.Dispose();
                _homeAssistant?.Dispose();
            }
        }
    }
}
