using System;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class FeedbackTests
    {
        [Test]
        public void Suggestion_FillsInTheSearch_AsThePinnedIssueAsks()
        {
            Assert.That(Feedback.Suggestion("  ace combat 6 "),
                Is.EqualTo("- **Game:** ace combat 6\n- **Port:** \n- **Listed on:** \n- **AI usage:** \n- **Notes:** "));
            Assert.That(Feedback.Suggestion(null), Does.StartWith("- **Game:** \n"));
        }

        [Test]
        public void BugReport_FillsInTheVersion()
        {
            Assert.That(Feedback.BugReport(new Version(0, 3, 0, 0)),
                Is.EqualTo("https://github.com/aHuddini/RecompNite/issues/new?template=bug.yml&version=0.3.0"));
        }
    }
}
