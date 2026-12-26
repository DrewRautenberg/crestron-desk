namespace Desk
{
    /// <summary>
    /// Touchpanel join numbers. Keep in step with ui/src/joins.js and docs/JOINS.md.
    /// </summary>
    public static class Joins
    {
        // Digital, panel -> processor (button presses)
        //   1..4  select input N
        public const uint InputSelectBase = 1;   // input N press = InputSelectBase + N - 1
        public const uint Disconnect = 9;        // send 0! (no input)
        public const uint Refresh = 10;

        // Digital, processor -> panel (feedback)
        //   1..4  input N is selected
        public const uint InputFeedbackBase = 1;
        public const uint SwitcherOnline = 20;

        // Analog, processor -> panel
        public const uint CurrentInput = 1;
        public const uint InputCount = 2;

        // Serial, processor -> panel
        public const uint StatusText = 1;
        public const uint FirmwareVersion = 2;
        public const uint InputNameBase = 11;    // input N name = InputNameBase + N - 1
    }
}
