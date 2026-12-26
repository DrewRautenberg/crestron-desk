using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Desk
{
    /// <summary>What a single line from the switcher means.</summary>
    public enum SisResponseKind
    {
        Unknown,
        /// <summary>"Chn2", the reply to "2!", "I", or a front-panel press.</summary>
        InputSelected,
        /// <summary>"E01", "E10", "E13".</summary>
        Error,
        /// <summary>"1.01", the reply to "Q".</summary>
        FirmwareVersion,
        /// <summary>"(C) Copyright ...", sent once at power-up.</summary>
        PowerUpBanner,
    }

    public sealed class SisResponse
    {
        public SisResponseKind Kind { get; }
        public int Value { get; }
        public string Text { get; }

        public SisResponse(SisResponseKind kind, int value, string text)
        {
            Kind = kind;
            Value = value;
            Text = text;
        }

        public override string ToString() => $"{Kind}({Value}, \"{Text}\")";
    }

    /// <summary>
    /// Turns the byte stream from an Extron SW USB series switcher into responses.
    /// No Crestron dependencies, so it can be unit-tested anywhere.
    /// SIS replies end in CR/LF; the parser splits on LF and ignores CRs.
    /// </summary>
    public sealed class ExtronSisParser
    {
        // "Chn1", "Chn 1", "Chn1 InACT1000 OutACT1 ..." (the "I" reply), or "USB1" (USB-only select).
        private static readonly Regex InputRx = new Regex(@"^(?:Chn|USB)\s*(\d+)", RegexOptions.IgnoreCase);
        private static readonly Regex ErrorRx = new Regex(@"^E(\d{2})$");
        private static readonly Regex VersionRx = new Regex(@"^\d+\.\d+(?:\.\d+)?$");

        private const int MaxBufferedChars = 1024;
        private readonly StringBuilder _buffer = new StringBuilder();

        /// <summary>Add received characters and return every complete line's response.</summary>
        public IList<SisResponse> Feed(string data)
        {
            var results = new List<SisResponse>();
            if (string.IsNullOrEmpty(data))
                return results;

            _buffer.Append(data);

            string text = _buffer.ToString();
            int start = 0;
            int lf;
            while ((lf = text.IndexOf('\n', start)) >= 0)
            {
                string line = text.Substring(start, lf - start).Trim('\r', ' ', '\t');
                start = lf + 1;
                if (line.Length > 0)
                    results.Add(ParseLine(line));
            }

            _buffer.Remove(0, start);

            // Never let line noise grow the buffer forever.
            if (_buffer.Length > MaxBufferedChars)
                _buffer.Clear();

            return results;
        }

        public void Reset() => _buffer.Clear();

        public static SisResponse ParseLine(string line)
        {
            Match m = InputRx.Match(line);
            if (m.Success)
                return new SisResponse(SisResponseKind.InputSelected, int.Parse(m.Groups[1].Value), line);

            m = ErrorRx.Match(line);
            if (m.Success)
                return new SisResponse(SisResponseKind.Error, int.Parse(m.Groups[1].Value), line);

            if (line.StartsWith("(C)", StringComparison.OrdinalIgnoreCase) ||
                line.IndexOf("Copyright", StringComparison.OrdinalIgnoreCase) >= 0)
                return new SisResponse(SisResponseKind.PowerUpBanner, 0, line);

            if (VersionRx.IsMatch(line))
                return new SisResponse(SisResponseKind.FirmwareVersion, 0, line);

            return new SisResponse(SisResponseKind.Unknown, 0, line);
        }

        public static string DescribeError(int code)
        {
            switch (code)
            {
                case 1: return "Invalid input number";
                case 10: return "Invalid command";
                case 13: return "Invalid value";
                default: return "Error E" + code.ToString("00");
            }
        }
    }
}
