using System.Collections.Generic;

namespace SimWorldHost.UI
{
    /// <summary>The English table: every key the host's newer screens use, and the text a player reads. Keep lines
    /// short and plain; a slot is <c>{0}</c>. A translation file uses the same keys.</summary>
    public static partial class Strings
    {
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            // The story recap: the end of a town, or the end of its story.
            ["recap.lossBanner"] = "Game over. No one is left.",
            ["recap.townSpan"] = "{0}: day {1} to day {2}",
            ["recap.townSpanNoName"] = "Day {0} to day {1}",
            ["recap.pageOverview"] = "The story",
            ["recap.pageAge"] = "Age {0} of {1}: {2}",
            ["recap.pagePeople"] = "Remembered",
            ["recap.ageDays"] = "Days {0} to {1}",
            ["recap.day"] = "Day {0}",
            ["recap.quietAge"] = "A quiet age. Nothing stood out.",
            ["recap.noPeople"] = "No one stood out.",
            ["recap.pageCount"] = "{0} / {1}",
            ["recap.back"] = "Back",
            ["recap.backTip"] = "Previous page [Left]",
            ["recap.next"] = "Next",
            ["recap.nextTip"] = "Next page [Right]",
            ["recap.keepWatching"] = "Keep watching",
            ["recap.keepWatchingTip"] = "Close this and watch the world go on [Esc]",
            ["recap.keepPlaying"] = "Keep playing",
            ["recap.keepPlayingTip"] = "Close this and play on in the same world [Esc]",
            ["recap.loadSave"] = "Load a save",
            ["recap.loadSaveTip"] = "Open the menu to load a save",
            ["recap.exitToTitle"] = "Exit to title",
            ["recap.cause"] = "Cause: {0}",
            ["recap.cause.Hunger"] = "Hunger",
            ["recap.cause.Cold"] = "Cold",
            ["recap.cause.Heat"] = "Heat",
            ["recap.cause.Raid"] = "Raiders",
            ["recap.cause.Sickness"] = "Sickness",
            ["recap.cause.Wounds"] = "Wounds",
            ["recap.cause.OldAge"] = "Old age",
            ["recap.cause.Childbirth"] = "Childbirth",
            ["recap.role.Founder"] = "Founder",
            ["recap.role.LongestLived"] = "Longest lived",
            ["recap.role.MostRemembered"] = "Most remembered",
            ["recap.with"] = "With {0}",
            ["recap.at"] = "At {0}",

            // Ending the story by choice.
            ["ending.later"] = "Later",
            ["ending.laterTip"] = "Hide this for now. It comes back when the offer changes.",
            ["ending.confirmTitle"] = "End the story here?",
            ["ending.confirmLine"] = "You will see the story of your town from its founding to today. The world keeps running, and you can play on.",
            ["ending.confirm"] = "End the story",
            ["ending.cancel"] = "Not yet",
            ["ending.cancelTip"] = "Go back to the game [Esc]",

            // The great work.
            ["greatwork.start"] = "Start",
            ["greatwork.stage"] = "Stage {0} of {1}: {2}",
            ["greatwork.percent"] = "{0}%",
            ["greatwork.doneTitle"] = "{0} complete",
            ["greatwork.doneLine"] = "Finished on day {0}. It will stand in the town's story.",
            ["greatwork.doneShort"] = "Complete",
            ["greatwork.close"] = "Close",

            // Outlaws on the roads.
            ["outlaws.title"] = "Outlaws",
            ["outlaws.band"] = "About {0} on the roads",
            ["outlaws.quiet"] = "Roads quiet for {0} more days",
            ["outlaws.pay"] = "Pay",
            ["outlaws.payCost"] = "Pay {0}",
            ["outlaws.pardon"] = "Pardon",
            ["outlaws.watch"] = "Watch roads",
            ["outlaws.endWatch"] = "End watch",
            ["outlaws.watchOut"] = "{0} on watch",
        };
    }
}
