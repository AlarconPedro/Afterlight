using System;

namespace LmpGlobal
{
    public static class KspCompatible
    {
        public static readonly Version MinKspVersion = new Version("1.12.0");
        public static readonly Version MaxKspVersion = new Version("1.13.99"); // OPM-KSP: o KSP Retooled se apresenta como 1.13.0
    }
}
