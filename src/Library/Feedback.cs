using System;
using RecompNite.Common;

namespace RecompNite.Library
{
    // what the player sends back: a port suggestion for the pinned issue, or an add-on bug report
    public static class Feedback
    {
        // the pinned issue's list, ready to paste as a comment, with the game the player searched for
        public static string Suggestion(string game) =>
            "- **Game:** " + (game ?? "").Trim() + "\n- **Port:** \n- **Listed on:** \n- **AI usage:** \n- **Notes:** ";

        // the bug form with the add-on's version filled in
        public static string BugReport(Version version) => Constants.BugReportUrl + Uri.EscapeDataString(version?.ToString(3) ?? "");
    }
}
