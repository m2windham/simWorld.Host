using System;
using SimWorld.God.View;
using SimWorld.Map.View;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SimWorldHost.UI
{
    /// <summary>Every kind of thing a button in the shell may do. A button with no entry here has no path.</summary>
    public enum Lever
    {
        /// <summary><see cref="GodCommands.IssueEdict"/>.</summary>
        IssueEdict,

        /// <summary><see cref="GodCommands.RescindEdict"/>.</summary>
        RescindEdict,

        /// <summary><see cref="GodCommands.OpenSettlement"/>.</summary>
        OpenSettlement,

        /// <summary><see cref="ITickPacer.Paused"/>: host pacing, not simulation state.</summary>
        Pause,

        /// <summary><see cref="ITickPacer.TicksPerSecond"/>: host pacing, not simulation state.</summary>
        TickRate,

        /// <summary><see cref="SimHarness.SaveGame"/>, the core's own Scribe persistence.</summary>
        SaveGame,

        /// <summary><see cref="SimHarness.LoadGame"/>, the core's own Scribe persistence.</summary>
        LoadGame,

        /// <summary><see cref="SimHarness.StartGame"/>, the core's own <c>Game.NewGame</c>.</summary>
        NewGame,

        /// <summary><see cref="GameMenu.OpenSetup"/>: opens the new-game box, host presentation only.</summary>
        SetupNewGame,

        /// <summary><see cref="GameMenu.CancelNewGame"/>: closes the new-game box.</summary>
        CancelNewGame,

        /// <summary><see cref="GameMenu.ChooseSlot"/>: which file Save and Load use, host only.</summary>
        ChooseSaveSlot,

        /// <summary><see cref="SimHarness.Seed"/>: the seed <c>Game.NewGame</c> is given, read only when a
        /// game starts.</summary>
        SetNewGameSeed,

        /// <summary><see cref="GodCommands.SetStoryteller"/>, asked of the new world once it starts.</summary>
        ChooseNewGameStoryteller,

        /// <summary><see cref="GodCommands.SetDifficulty"/>, asked of the new world once it starts.</summary>
        ChooseNewGameDifficulty,

        /// <summary><see cref="GameMenu.AskSave"/>: saves, asking first before it writes over a slot.</summary>
        AskSaveGame,

        /// <summary><see cref="GameMenu.AskLoad"/>: asks before a load ends the running world.</summary>
        AskLoadGame,

        /// <summary><see cref="GameMenu.CancelAsk"/>: closes the question, nothing saved or loaded.</summary>
        CancelSaveOrLoad,

        /// <summary><see cref="EraBanner.Close"/>: closes the new-era card.</summary>
        CloseEraBanner,

        /// <summary><see cref="IsoCamera.Recenter"/>: a host camera move.</summary>
        RecenterView,

        /// <summary><see cref="MapCommands.PlaceBlueprint"/>.</summary>
        PlaceBlueprint,

        /// <summary><see cref="MapCommands.CancelDesignation"/>.</summary>
        CancelDesignation,

        /// <summary><see cref="MapCommands.MarkStockpile"/>.</summary>
        MarkStockpile,

        /// <summary><see cref="MapCommands.MarkGrowingZone"/>.</summary>
        MarkGrowingZone,

        /// <summary><see cref="GodViewSnapshot.CitizensOf"/>: the Citizens tab of the register reads the roster.</summary>
        ViewRoster,

        /// <summary><see cref="GodViewSnapshot.WorkPrioritiesOf"/>: the Work tab reads the work table.</summary>
        ViewWorkPriorities,

        /// <summary><see cref="GodCommands.SetWorkPriority"/>.</summary>
        SetWorkPriority,

        /// <summary><see cref="GodViewSnapshot.Research"/>: the Research tab reads the project list.</summary>
        ViewResearch,

        /// <summary><see cref="GodCommands.SetResearchProject"/>.</summary>
        SetResearchProject,

        /// <summary><see cref="GodViewSnapshot.VisitingTraders"/>: the Trade tab reads the caravans present.</summary>
        ViewTrade,

        /// <summary><see cref="GodCommands.BuyFromTrader"/>.</summary>
        BuyFromTrader,

        /// <summary><see cref="GodCommands.SellToTrader"/>.</summary>
        SellToTrader,

        /// <summary><see cref="GodCommands.GiftToTrader"/>.</summary>
        GiftToTrader,

        /// <summary><see cref="GodViewSnapshot.Civilizations"/>: the Diplomacy tab reads the other civilizations.</summary>
        ViewDiplomacy,

        /// <summary><see cref="GodCommands.DeclareWar"/>.</summary>
        DeclareWar,

        /// <summary><see cref="GodCommands.MakePeace"/>.</summary>
        MakePeace,

        /// <summary><see cref="GodViewSnapshot.Storyteller"/>: the Story tab reads the storyteller and difficulty.</summary>
        ViewStoryteller,

        /// <summary><see cref="GodCommands.SetStoryteller"/>.</summary>
        SetStoryteller,

        /// <summary><see cref="GodCommands.SetDifficulty"/>.</summary>
        SetDifficulty,

        /// <summary><see cref="GodCommands.SignTreaty"/>.</summary>
        SignTreaty,

        /// <summary><see cref="RoleCatalogue.Roles"/>: the Roles tab reads the role catalogue.</summary>
        ViewRoles,

        /// <summary><see cref="GodCommands.ApplyRoleToSettlement"/>.</summary>
        ApplyRoleToSettlement,

        /// <summary><see cref="GodCommands.ApplyRoleToCivilization"/>.</summary>
        ApplyRoleToCivilization,

        /// <summary><see cref="GodViewSnapshot.Alerts"/>: an alert chip opens the core's explanation.</summary>
        ViewAlerts,

        /// <summary><see cref="GodViewSnapshot.Letters"/>: the Letters tab reads the letter feed.</summary>
        ViewLetters,

        /// <summary><see cref="GodCommands.DismissLetter"/>.</summary>
        DismissLetter,

        /// <summary><see cref="GodCommands.ResolveLetterChoice"/>.</summary>
        ResolveLetterChoice,

        /// <summary><see cref="GodViewSnapshot.ChronicleSince"/>: the Chronicle tab reads the history feed.</summary>
        ViewChronicle,

        /// <summary><see cref="MapCommands.QueueBill"/>.</summary>
        QueueBill,

        /// <summary><see cref="MapCommands.SetBillSuspended"/>.</summary>
        SetBillSuspended,

        /// <summary><see cref="MapCommands.UnmarkZone"/>.</summary>
        UnmarkZone,

        /// <summary><see cref="MapCommands.SetStockpileFilter"/>.</summary>
        SetStockpileFilter,

        /// <summary><see cref="BuildPanel.ShowSection"/>: which of the build panel's lists is drawn. Host layout,
        /// not simulation state.</summary>
        ShowBuildSection,

        /// <summary><see cref="MapCommands.SetHomeArea"/>.</summary>
        SetHomeArea,

        /// <summary><see cref="MapCommands.SetSnowClearArea"/>.</summary>
        SetSnowClearArea,

        /// <summary><see cref="MapCommands.SetMedicalCare"/>.</summary>
        SetMedicalCare,

        /// <summary><see cref="MapCommands.OrderJob"/>.</summary>
        OrderJob,

        /// <summary><see cref="MapCommands.CancelOrder"/>.</summary>
        CancelOrder,

        /// <summary><see cref="MapCommands.Designate(string, System.Collections.Generic.IReadOnlyList{SimWorld.Map.IntVec3})"/>.</summary>
        Designate,

        /// <summary><see cref="MapCommands.RemoveDesignations(string, System.Collections.Generic.IReadOnlyList{SimWorld.Map.IntVec3})"/>.</summary>
        RemoveDesignations,

        /// <summary><see cref="MapCommands.SetSettlementInitiative"/>.</summary>
        SetSettlementInitiative,

        /// <summary><see cref="GodViewSnapshot.Citizen"/>: a Citizens row, a citizen on the map or an alert's
        /// culprit opens that citizen's detail.</summary>
        ViewCitizen,

        /// <summary><see cref="CitizenPanel.Close"/>: closes the detail. Host layout, not simulation state.</summary>
        CloseCitizen,

        /// <summary><see cref="GodViewSnapshot.Era"/>: the era readout opens the missing gates.</summary>
        ViewEra,

        /// <summary><see cref="IsoCamera.FocusCell"/>: a letter's "Jump to" pans the camera to where it
        /// happened (opening that settlement first through <see cref="GodCommands.OpenSettlement"/>). Host
        /// camera, not simulation state.</summary>
        JumpToEvent,

        /// <summary><see cref="UiShell.ShowNextDecision"/>: opens the register where a waiting decision is answered.</summary>
        ShowDecision,

        /// <summary><see cref="HostOptions.SetPauseOn"/>: whether one kind of news pauses the game. A host option, not
        /// simulation state.</summary>
        SetPauseOnDecisions,

        /// <summary><see cref="HostOptions.DayNight"/>: how the host lights the hour, not simulation state.</summary>
        SetDayNight,

        /// <summary><see cref="Audio.AudioVolumes.Set"/>: a sound group's volume, per user, not simulation state.</summary>
        SetVolume,

        /// <summary><see cref="GameMenu.ChooseAutosave"/>: which autosave Load uses, host only.</summary>
        ChooseAutosave,

        /// <summary><see cref="StyledEdictPanel.ToggleOpen"/>: opens or closes the edict drawer. Host layout.</summary>
        ShowEdicts,

        /// <summary><see cref="StyledEdictPanel.ToggleOtherEras"/>: unfolds the edicts of other eras. Host layout.</summary>
        ShowOtherEraEdicts,

        /// <summary><see cref="GodCommands.SetHeritage"/>.</summary>
        SetHeritage,

        /// <summary><see cref="FirstSteps.Close"/>: closes the first-steps card for good. A host option.</summary>
        CloseFirstSteps,

        /// <summary><see cref="GodViewSnapshot.StrikeOptions"/>: the Strike tab reads the camps within march.</summary>
        ViewStrikes,

        /// <summary><see cref="GodCommands.StrikeCamp"/>.</summary>
        StrikeCamp,

        /// <summary><see cref="StrikePanel.SetFighters"/>: how many a row would send, host state until Send.</summary>
        ChooseStrikeFighters,

        /// <summary><see cref="FirstDaysHints.Dismiss"/>: "Got it" closes a first-days hint. Host layout.</summary>
        DismissHint,

        /// <summary><see cref="HostOptions.Hints"/>: the first-days hints on or off. A host option, not simulation
        /// state.</summary>
        SetHints,

        /// <summary><see cref="UiShell.ToggleBuild"/>: the dock's Build opens or closes the build column (build and
        /// the edicts drawer). Host layout.</summary>
        ShowBuild,

        /// <summary><see cref="UiShell.ToggleMenu"/>: opens or closes the game menu (also Escape). Host layout.</summary>
        ShowGameMenu,

        /// <summary><see cref="TitleScreen.Quit"/>: the title's Quit ends the program. Host only.</summary>
        QuitGame,

        /// <summary><see cref="RosterPanel.SortBy"/>: orders the People page by a column. Host view.</summary>
        SortRoster,

        /// <summary><see cref="StockReadout.ToggleFull"/>: the stock card shows every kind or its first few. Host layout.</summary>
        ShowFullStock,

        /// <summary><see cref="LettersPanel.ShowOlder"/>: the Letters page shows the next page of older letters. Host
        /// layout.</summary>
        ShowOlderLetters,

        /// <summary><see cref="IsoCamera.FocusCell"/>: "Go" on a Needs-you row pans the camera to that citizen. Host
        /// camera, not simulation state.</summary>
        FocusCitizen,

        /// <summary><see cref="UiShell.OrderCitizen"/>: the citizen card's Order selects their cell, which offers
        /// the orders (<see cref="MapCommands.OrderJob"/>) beside the inspector. Host selection.</summary>
        ShowOrders,

        /// <summary><see cref="GodCommands.ChooseEraPath"/>: the era's civic path, one pick per era inside its window.</summary>
        ChooseEraPath,

        /// <summary><see cref="UiShell.OpenEraPath"/>: the badge's path line opens the era's path page. Host layout.</summary>
        ShowEraPath,

        /// <summary><see cref="EraPathPage.Close"/>: closes the path page; the town's path stands. Host layout.</summary>
        CloseEraPath,

        /// <summary><see cref="BuildFinishedNotice.Close"/>: closes the "is finished" card. Host layout.</summary>
        DismissBuildNotice,

        /// <summary><see cref="SettingsPanel.Toggle"/>: the game menu's gear opens the Settings page. Host layout.</summary>
        ShowSettings,

        /// <summary><see cref="DisplayOptions.Cycle"/>: a Settings row's arrows. Display and interface settings, per
        /// user, not simulation state.</summary>
        SetDisplayOption,

        /// <summary><see cref="DisplayOptions.ResetAll"/>: Settings' Reset puts the game's own defaults back. Host only.</summary>
        ResetDisplay,

        /// <summary><see cref="SettingsPanel.Close"/>: closes the Settings page. Host layout.</summary>
        CloseSettings,

        /// <summary><see cref="SessionFlow.ExitToTitle"/>: back to the title, asking to save first. Host only.</summary>
        ExitToTitle,

        /// <summary><see cref="SessionFlow.Quit"/>: the game menu's Quit, asking to save first. Host only.</summary>
        AskQuit,

        /// <summary><see cref="SessionFlow.SaveAndLeave"/>: the leave prompt's Save, through
        /// <see cref="SimHarness.SaveGame"/>, then leaves.</summary>
        SaveAndLeave,

        /// <summary><see cref="SessionFlow.LeaveWithoutSaving"/>: the leave prompt's Don't save. Host only.</summary>
        LeaveWithoutSaving,

        /// <summary><see cref="SessionFlow.CancelLeave"/>: the leave prompt's Cancel. Host only.</summary>
        CancelLeave,

        /// <summary><see cref="TownLostCard.KeepWatching"/>: closes the town-lost card; the clock runs on. Host layout.</summary>
        KeepWatching,

        /// <summary><see cref="CreditsPanel.Show"/>: the title's Credits. Host layout.</summary>
        ShowCredits,

        /// <summary><see cref="CreditsPanel.Close"/>: closes the credits. Host layout.</summary>
        CloseCredits,

        /// <summary><see cref="FaultNotice.Dismiss"/>: closes the error notice. Host layout.</summary>
        DismissFault,

        /// <summary><see cref="StoryRecapCard.Step"/>: the recap's Back and Next. Host layout.</summary>
        RecapStep,

        /// <summary><see cref="StoryRecapCard.Close"/>: closes the recap; the clock runs on. Host layout.</summary>
        CloseRecap,

        /// <summary><see cref="EndingOffer.Ask"/>: opens the prompt before ending the story. Host only.</summary>
        AskEndStory,

        /// <summary><see cref="EndingOffer.Cancel"/>: the prompt's Not yet. Host only.</summary>
        CancelEndStory,

        /// <summary><see cref="EndingOffer.Hide"/>: puts the ending notice aside until the offer changes. Host only.</summary>
        HideEndingOffer,

        /// <summary><see cref="GodCommands.EndStory"/>.</summary>
        EndStory,

        /// <summary><see cref="GodCommands.StartGreatWork"/>.</summary>
        StartGreatWork,

        /// <summary><see cref="GreatWorkCard.DismissCelebration"/>: closes the great work's celebration card. Host layout.</summary>
        DismissGreatWorkNotice,

        /// <summary><see cref="GodCommands.PayOutlaws"/>.</summary>
        PayOutlaws,

        /// <summary><see cref="GodCommands.PardonOutlaws"/>.</summary>
        PardonOutlaws,

        /// <summary><see cref="GodCommands.PostRoadWatch"/>.</summary>
        PostRoadWatch,

        /// <summary><see cref="GodCommands.EndRoadWatch"/>.</summary>
        EndRoadWatch,

        /// <summary><see cref="OutlawCard.Close"/>: puts the outlaw card aside until the band's state changes. Host layout.</summary>
        HideOutlawCard,

        /// <summary><see cref="GreatWorkCard.Close"/>: puts the great work card aside until the work moves on. Host layout.</summary>
        HideGreatWorkCard,

        /// <summary><see cref="UiShell.PutDecisionAside"/>: the decision card stops naming this decision (it waits on
        /// its page). Host layout.</summary>
        PutDecisionAside,

        /// <summary><see cref="ResearchNotice.Close"/>: closes the research notice; the scholars' choice stands. Host
        /// layout.</summary>
        CloseResearchNotice,

        /// <summary><see cref="ObjectiveCard.Close"/>: puts the objective aside until the next step changes. Host layout.</summary>
        HideObjective,
    }

    /// <summary>
    /// Sits beside every <c>Button</c> the shell builds and names the one seam call that button makes.
    /// §9's lever test made checkable: <c>UiShellTests</c> walks every button under the shell and fails on
    /// one without a tag, or with a tag whose <see cref="Target"/> is not a public member of the type named.
    ///
    /// <para/>It also clears the EventSystem selection after each click. The legacy Input Manager's Submit
    /// axis includes Space, so a button left selected after a click would fire again when the player
    /// presses Space to pause: a second Issue, a second Load.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UiLever : MonoBehaviour
    {
        [SerializeField] private Lever _lever;

        public Lever Lever => _lever;

        /// <summary>Tags <paramref name="button"/> with the call it makes. Idempotent: a row whose button
        /// changes meaning (Issue to Rescind) re-tags it on each render.</summary>
        public static UiLever Tag(UnityEngine.UI.Button button, Lever lever)
        {
            UiLever tag = button.gameObject.GetComponent<UiLever>();
            if (tag == null)
            {
                tag = button.gameObject.AddComponent<UiLever>();
                button.onClick.AddListener(Deselect);
            }
            tag._lever = lever;
            return tag;
        }

        /// <summary>Tags <paramref name="slider"/> with the call it makes, as <see cref="Tag(UnityEngine.UI.Button, Lever)"/>
        /// does a button.</summary>
        public static UiLever Tag(UnityEngine.UI.Slider slider, Lever lever)
        {
            UiLever tag = slider.gameObject.GetComponent<UiLever>();
            if (tag == null) tag = slider.gameObject.AddComponent<UiLever>();
            tag._lever = lever;
            return tag;
        }

        /// <summary>The type and public member a lever reaches. The only place that mapping is written.</summary>
        public static (Type type, string member) Target(Lever lever)
        {
            switch (lever)
            {
                case Lever.IssueEdict: return (typeof(GodCommands), nameof(GodCommands.IssueEdict));
                case Lever.RescindEdict: return (typeof(GodCommands), nameof(GodCommands.RescindEdict));
                case Lever.OpenSettlement: return (typeof(GodCommands), nameof(GodCommands.OpenSettlement));
                case Lever.Pause: return (typeof(ITickPacer), nameof(ITickPacer.Paused));
                case Lever.TickRate: return (typeof(ITickPacer), nameof(ITickPacer.TicksPerSecond));
                case Lever.SaveGame: return (typeof(SimHarness), nameof(SimHarness.SaveGame));
                case Lever.LoadGame: return (typeof(SimHarness), nameof(SimHarness.LoadGame));
                case Lever.NewGame: return (typeof(SimHarness), nameof(SimHarness.StartGame));
                case Lever.PlaceBlueprint: return (typeof(MapCommands), nameof(MapCommands.PlaceBlueprint));
                case Lever.CancelDesignation: return (typeof(MapCommands), nameof(MapCommands.CancelDesignation));
                case Lever.MarkStockpile: return (typeof(MapCommands), nameof(MapCommands.MarkStockpile));
                case Lever.MarkGrowingZone: return (typeof(MapCommands), nameof(MapCommands.MarkGrowingZone));
                case Lever.ViewRoster: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.CitizensOf));
                case Lever.ViewWorkPriorities: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.WorkPrioritiesOf));
                case Lever.SetWorkPriority: return (typeof(GodCommands), nameof(GodCommands.SetWorkPriority));
                case Lever.ViewResearch: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Research));
                case Lever.SetResearchProject: return (typeof(GodCommands), nameof(GodCommands.SetResearchProject));
                case Lever.ViewTrade: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.VisitingTraders));
                case Lever.BuyFromTrader: return (typeof(GodCommands), nameof(GodCommands.BuyFromTrader));
                case Lever.SellToTrader: return (typeof(GodCommands), nameof(GodCommands.SellToTrader));
                case Lever.GiftToTrader: return (typeof(GodCommands), nameof(GodCommands.GiftToTrader));
                case Lever.ViewDiplomacy: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Civilizations));
                case Lever.DeclareWar: return (typeof(GodCommands), nameof(GodCommands.DeclareWar));
                case Lever.MakePeace: return (typeof(GodCommands), nameof(GodCommands.MakePeace));
                case Lever.ViewStoryteller: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Storyteller));
                case Lever.SetStoryteller: return (typeof(GodCommands), nameof(GodCommands.SetStoryteller));
                case Lever.SetDifficulty: return (typeof(GodCommands), nameof(GodCommands.SetDifficulty));
                case Lever.SignTreaty: return (typeof(GodCommands), nameof(GodCommands.SignTreaty));
                case Lever.ViewRoles: return (typeof(RoleCatalogue), nameof(RoleCatalogue.Roles));
                case Lever.ApplyRoleToSettlement: return (typeof(GodCommands), nameof(GodCommands.ApplyRoleToSettlement));
                case Lever.ApplyRoleToCivilization: return (typeof(GodCommands), nameof(GodCommands.ApplyRoleToCivilization));
                case Lever.ViewAlerts: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Alerts));
                case Lever.ViewLetters: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Letters));
                case Lever.DismissLetter: return (typeof(GodCommands), nameof(GodCommands.DismissLetter));
                case Lever.ResolveLetterChoice: return (typeof(GodCommands), nameof(GodCommands.ResolveLetterChoice));
                case Lever.ViewChronicle: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.ChronicleSince));
                case Lever.QueueBill: return (typeof(MapCommands), nameof(MapCommands.QueueBill));
                case Lever.SetBillSuspended: return (typeof(MapCommands), nameof(MapCommands.SetBillSuspended));
                case Lever.UnmarkZone: return (typeof(MapCommands), nameof(MapCommands.UnmarkZone));
                case Lever.SetStockpileFilter: return (typeof(MapCommands), nameof(MapCommands.SetStockpileFilter));
                case Lever.ShowBuildSection: return (typeof(BuildPanel), nameof(BuildPanel.ShowSection));
                case Lever.SetHomeArea: return (typeof(MapCommands), nameof(MapCommands.SetHomeArea));
                case Lever.SetSnowClearArea: return (typeof(MapCommands), nameof(MapCommands.SetSnowClearArea));
                case Lever.SetMedicalCare: return (typeof(MapCommands), nameof(MapCommands.SetMedicalCare));
                case Lever.OrderJob: return (typeof(MapCommands), nameof(MapCommands.OrderJob));
                case Lever.CancelOrder: return (typeof(MapCommands), nameof(MapCommands.CancelOrder));
                case Lever.Designate: return (typeof(MapCommands), nameof(MapCommands.Designate));
                case Lever.RemoveDesignations: return (typeof(MapCommands), nameof(MapCommands.RemoveDesignations));
                case Lever.SetSettlementInitiative: return (typeof(MapCommands), nameof(MapCommands.SetSettlementInitiative));
                case Lever.ViewCitizen: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Citizen));
                case Lever.CloseCitizen: return (typeof(CitizenPanel), nameof(CitizenPanel.Close));
                case Lever.ViewEra: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.Era));
                case Lever.JumpToEvent: return (typeof(IsoCamera), nameof(IsoCamera.FocusCell));
                case Lever.AskSaveGame: return (typeof(GameMenu), nameof(GameMenu.AskSave));
                case Lever.AskLoadGame: return (typeof(GameMenu), nameof(GameMenu.AskLoad));
                case Lever.CancelSaveOrLoad: return (typeof(GameMenu), nameof(GameMenu.CancelAsk));
                case Lever.CloseEraBanner: return (typeof(EraBanner), nameof(EraBanner.Close));
                case Lever.RecenterView: return (typeof(IsoCamera), nameof(IsoCamera.Recenter));
                case Lever.SetupNewGame: return (typeof(GameMenu), nameof(GameMenu.OpenSetup));
                case Lever.CancelNewGame: return (typeof(GameMenu), nameof(GameMenu.CancelNewGame));
                case Lever.ChooseSaveSlot: return (typeof(GameMenu), nameof(GameMenu.ChooseSlot));
                case Lever.SetNewGameSeed: return (typeof(SimHarness), nameof(SimHarness.Seed));
                case Lever.ChooseNewGameStoryteller: return (typeof(GodCommands), nameof(GodCommands.SetStoryteller));
                case Lever.ChooseNewGameDifficulty: return (typeof(GodCommands), nameof(GodCommands.SetDifficulty));
                case Lever.ShowDecision: return (typeof(UiShell), nameof(UiShell.ShowNextDecision));
                case Lever.SetPauseOnDecisions: return (typeof(HostOptions), nameof(HostOptions.SetPauseOn));
                case Lever.SetDayNight: return (typeof(HostOptions), nameof(HostOptions.DayNight));
                case Lever.SetVolume: return (typeof(Audio.AudioVolumes), nameof(Audio.AudioVolumes.Set));
                case Lever.ChooseAutosave: return (typeof(GameMenu), nameof(GameMenu.ChooseAutosave));
                case Lever.ShowEdicts: return (typeof(StyledEdictPanel), nameof(StyledEdictPanel.ToggleOpen));
                case Lever.CloseFirstSteps: return (typeof(FirstSteps), nameof(FirstSteps.Close));
                case Lever.DismissHint: return (typeof(FirstDaysHints), nameof(FirstDaysHints.Dismiss));
                case Lever.SetHints: return (typeof(HostOptions), nameof(HostOptions.Hints));
                case Lever.ShowOtherEraEdicts: return (typeof(StyledEdictPanel), nameof(StyledEdictPanel.ToggleOtherEras));
                case Lever.SetHeritage: return (typeof(GodCommands), nameof(GodCommands.SetHeritage));
                case Lever.ViewStrikes: return (typeof(GodViewSnapshot), nameof(GodViewSnapshot.StrikeOptions));
                case Lever.StrikeCamp: return (typeof(GodCommands), nameof(GodCommands.StrikeCamp));
                case Lever.ChooseStrikeFighters: return (typeof(StrikePanel), nameof(StrikePanel.SetFighters));
                case Lever.ShowBuild: return (typeof(UiShell), nameof(UiShell.ToggleBuild));
                case Lever.ShowGameMenu: return (typeof(UiShell), nameof(UiShell.ToggleMenu));
                case Lever.QuitGame: return (typeof(TitleScreen), nameof(TitleScreen.Quit));
                case Lever.SortRoster: return (typeof(RosterPanel), nameof(RosterPanel.SortBy));
                case Lever.ShowFullStock: return (typeof(StockReadout), nameof(StockReadout.ToggleFull));
                case Lever.ShowOlderLetters: return (typeof(LettersPanel), nameof(LettersPanel.ShowOlder));
                case Lever.FocusCitizen: return (typeof(IsoCamera), nameof(IsoCamera.FocusCell));
                case Lever.ShowOrders: return (typeof(UiShell), nameof(UiShell.OrderCitizen));
                case Lever.ChooseEraPath: return (typeof(GodCommands), nameof(GodCommands.ChooseEraPath));
                case Lever.ShowEraPath: return (typeof(UiShell), nameof(UiShell.OpenEraPath));
                case Lever.CloseEraPath: return (typeof(EraPathPage), nameof(EraPathPage.Close));
                case Lever.DismissBuildNotice: return (typeof(BuildFinishedNotice), nameof(BuildFinishedNotice.Close));
                case Lever.ShowSettings: return (typeof(SettingsPanel), nameof(SettingsPanel.Toggle));
                case Lever.SetDisplayOption: return (typeof(DisplayOptions), nameof(DisplayOptions.Cycle));
                case Lever.ResetDisplay: return (typeof(DisplayOptions), nameof(DisplayOptions.ResetAll));
                case Lever.CloseSettings: return (typeof(SettingsPanel), nameof(SettingsPanel.Close));
                case Lever.ExitToTitle: return (typeof(SessionFlow), nameof(SessionFlow.ExitToTitle));
                case Lever.AskQuit: return (typeof(SessionFlow), nameof(SessionFlow.Quit));
                case Lever.SaveAndLeave: return (typeof(SessionFlow), nameof(SessionFlow.SaveAndLeave));
                case Lever.LeaveWithoutSaving: return (typeof(SessionFlow), nameof(SessionFlow.LeaveWithoutSaving));
                case Lever.CancelLeave: return (typeof(SessionFlow), nameof(SessionFlow.CancelLeave));
                case Lever.KeepWatching: return (typeof(TownLostCard), nameof(TownLostCard.KeepWatching));
                case Lever.ShowCredits: return (typeof(CreditsPanel), nameof(CreditsPanel.Show));
                case Lever.CloseCredits: return (typeof(CreditsPanel), nameof(CreditsPanel.Close));
                case Lever.DismissFault: return (typeof(FaultNotice), nameof(FaultNotice.Dismiss));
                case Lever.RecapStep: return (typeof(StoryRecapCard), nameof(StoryRecapCard.Step));
                case Lever.CloseRecap: return (typeof(StoryRecapCard), nameof(StoryRecapCard.Close));
                case Lever.AskEndStory: return (typeof(EndingOffer), nameof(EndingOffer.Ask));
                case Lever.CancelEndStory: return (typeof(EndingOffer), nameof(EndingOffer.Cancel));
                case Lever.HideEndingOffer: return (typeof(EndingOffer), nameof(EndingOffer.Hide));
                case Lever.EndStory: return (typeof(GodCommands), nameof(GodCommands.EndStory));
                case Lever.StartGreatWork: return (typeof(GodCommands), nameof(GodCommands.StartGreatWork));
                case Lever.DismissGreatWorkNotice: return (typeof(GreatWorkCard), nameof(GreatWorkCard.DismissCelebration));
                case Lever.PayOutlaws: return (typeof(GodCommands), nameof(GodCommands.PayOutlaws));
                case Lever.PardonOutlaws: return (typeof(GodCommands), nameof(GodCommands.PardonOutlaws));
                case Lever.PostRoadWatch: return (typeof(GodCommands), nameof(GodCommands.PostRoadWatch));
                case Lever.EndRoadWatch: return (typeof(GodCommands), nameof(GodCommands.EndRoadWatch));
                case Lever.HideOutlawCard: return (typeof(OutlawCard), nameof(OutlawCard.Close));
                case Lever.HideGreatWorkCard: return (typeof(GreatWorkCard), nameof(GreatWorkCard.Close));
                case Lever.PutDecisionAside: return (typeof(UiShell), nameof(UiShell.PutDecisionAside));
                case Lever.CloseResearchNotice: return (typeof(ResearchNotice), nameof(ResearchNotice.Close));
                case Lever.HideObjective: return (typeof(ObjectiveCard), nameof(ObjectiveCard.Close));
                default: throw new ArgumentOutOfRangeException(nameof(lever), lever, "No seam call for this lever.");
            }
        }

        private static void Deselect()
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
