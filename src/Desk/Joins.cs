namespace Desk
{
    /// <summary>
    /// Touchpanel join numbers. Keep in step with ui/src/joins.js and docs/JOINS.md.
    /// </summary>
    public static class Joins
    {
        // Digital, panel -> processor (button presses)
        //   1..4  select source N (USB and both monitors)
        public const uint SourceSelectBase = 1;  // source N press = SourceSelectBase + N - 1
        public const uint None = 9;              // unroute the USB and both monitors
        public const uint Refresh = 10;
        //   31..34 / 41..44  manual route: HDMI input N to the left / right monitor
        public const uint LeftVideoSelectBase = 31;   // left HDMI input N press = base + N - 1
        public const uint LeftVideoNone = 35;
        public const uint RightVideoSelectBase = 41;
        public const uint RightVideoNone = 45;
        public const int VideoInputCount = 4;         // HD-MD4X1-4K-E
        public const uint AutoSwitchToggle = 50;      // press: turn switching on docking on or off
        //   61..68  turn on Home Assistant scene N
        public const uint SceneSelectBase = 61;       // scene N press = SceneSelectBase + N - 1
        public const int MaxScenes = 8;

        // Digital, processor -> panel (feedback)
        //   1..4  source N is selected
        public const uint SourceFeedbackBase = 1;
        public const uint NoneFeedback = 9;      // USB and every online monitor have nothing routed
        public const uint SwitcherOnline = 20;   // Extron USB switcher
        public const uint LeftVideoOnline = 21;
        public const uint RightVideoOnline = 22;
        public const uint HomeAssistantOnline = 23;
        public const uint AutoSwitchOn = 50;     // switching on docking is on
        //   51..54  source N has a video signal
        public const uint SourceSignalBase = 51;

        // Analog, processor -> panel
        public const uint CurrentUsbInput = 1;
        public const uint SourceCount = 2;
        public const uint LeftVideoInput = 3;    // HDMI input on the left monitor (0 = none)
        public const uint RightVideoInput = 4;
        public const uint SceneCount = 5;
        public const uint ActiveScene = 6;       // scene used last, from anywhere (0 = none)

        // Serial, processor -> panel
        public const uint StatusText = 1;
        public const uint FirmwareVersion = 2;
        public const uint HomeAssistantStatus = 3;
        public const uint SourceNameBase = 11;   // source N name = SourceNameBase + N - 1
        public const uint HdmiInputNameBase = 21; // what HDMI input N is plugged into (both switchers), or ""
        public const uint SceneNameBase = 31;    // scene N name = SceneNameBase + N - 1

        /// <summary>Is this join a source button? Gives the source number (1-based).</summary>
        public static bool TrySource(uint join, int sourceCount, out int source)
        {
            source = 0;
            if (join < SourceSelectBase || join >= SourceSelectBase + sourceCount)
                return false;
            source = (int)(join - SourceSelectBase + 1);
            return true;
        }

        /// <summary>Is this join a scene button? Gives the scene number (1-based).</summary>
        public static bool TryScene(uint join, int sceneCount, out int scene)
        {
            scene = 0;
            if (join < SceneSelectBase || join >= SceneSelectBase + sceneCount)
                return false;
            scene = (int)(join - SceneSelectBase + 1);
            return true;
        }

        /// <summary>Is this join one monitor's manual video button? Gives the HDMI input it asks for (0 = none).</summary>
        public static bool TryManualVideo(uint join, uint selectBase, uint noneJoin, out int input)
        {
            input = 0;
            if (join == noneJoin)
                return true;
            if (join < selectBase || join >= selectBase + VideoInputCount)
                return false;
            input = (int)(join - selectBase + 1);
            return true;
        }
    }
}
