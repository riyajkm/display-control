namespace DisplayControl
{
    // Names for the standard MCCS colour preset and input source values.
    static class VcpNames
    {
        public static string Preset(byte v)
        {
            switch (v)
            {
                case 0x01: return "sRGB";
                case 0x02: return "Native";
                case 0x03: return "4000 K";
                case 0x04: return "5000 K";
                case 0x05: return "6500 K";
                case 0x06: return "7500 K";
                case 0x07: return "8200 K";
                case 0x08: return "9300 K";
                case 0x09: return "10000 K";
                case 0x0A: return "11500 K";
                case 0x0B: return "User 1";
                case 0x0C: return "User 2";
                case 0x0D: return "User 3";
                default: return "Preset 0x" + v.ToString("X2");
            }
        }

        public static string Input(byte v)
        {
            switch (v)
            {
                case 0x01: return "VGA 1";
                case 0x02: return "VGA 2";
                case 0x03: return "DVI 1";
                case 0x04: return "DVI 2";
                case 0x05: return "Composite 1";
                case 0x06: return "Composite 2";
                case 0x07: return "S-Video 1";
                case 0x08: return "S-Video 2";
                case 0x0F: return "DisplayPort 1";
                case 0x10: return "DisplayPort 2";
                case 0x11: return "HDMI 1";
                case 0x12: return "HDMI 2";
                case 0x13: return "HDMI 3";
                case 0x1B: return "USB-C";
                default: return "Input 0x" + v.ToString("X2");
            }
        }
    }
}
