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

        // Digital, processor -> panel (feedback)
        //   1..4  source N is selected
        public const uint SourceFeedbackBase = 1;
        public const uint NoneFeedback = 9;      // USB and every online monitor have nothing routed
        public const uint SwitcherOnline = 20;   // Extron USB switcher
        public const uint LeftVideoOnline = 21;
        public const uint RightVideoOnline = 22;

        // Analog, processor -> panel
        public const uint CurrentUsbInput = 1;
        public const uint SourceCount = 2;
        public const uint LeftVideoInput = 3;    // HDMI input on the left monitor (0 = none)
        public const uint RightVideoInput = 4;

        // Serial, processor -> panel
        public const uint StatusText = 1;
        public const uint FirmwareVersion = 2;
        public const uint SourceNameBase = 11;   // source N name = SourceNameBase + N - 1
        public const uint HdmiInputNameBase = 21; // what HDMI input N is plugged into (both switchers), or ""
    }
}
