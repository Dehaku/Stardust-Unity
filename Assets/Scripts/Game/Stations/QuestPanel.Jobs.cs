using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Quest window's jobs: a finished chain's prize still to be picked (from any station), the jobs taken here, what the station offers, and its Body
/// delivery request, all in one list of cards.
/// </summary>
public sealed partial class QuestPanel
{
    RectTransform jobList;
    TMP_Text jobCount;
    int jobsSig;
    readonly List<Action> jobRefresh = new List<Action>();
    /// <summary>The list's buttons that ask twice.</summary>
    readonly List<ConfirmClick> sures = new List<ConfirmClick>();

    void BuildJobsColumn(RectTransform column)
    {
        RectTransform body = Ui.Section(column, "JOBS", "");
        jobCount = Ui.Label(column, "", 16f, Ui.Dim, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight);
        jobCount.rectTransform.TopRight(16f, 8f, 160f, 28f);
        jobList = Ui.Scroll(Ui.Node("List", body).Stretch(10f, 0f, 4f, 10f), 8f); // cards 396 wide
    }

    int JobsSig(PlayerState state)
    {
        unchecked
        {
            int h = QuestDesk.OffersSig(station);
            IReadOnlyList<ActiveJob> active = state.Jobs.Active;
            for (int i = 0; i < active.Count; i++)
                if (active[i].StationKey == stationKey) h = h * 31 + active[i].Id * 32 + active[i].Step * 4 + (active[i].Shown ? 2 : 0) + (state.Jobs.PaysInKind(active[i]) ? 1 : 0);
            IReadOnlyList<BlueprintChoice> choices = state.Jobs.Choices;
            for (int i = 0; i < choices.Count; i++) h = h * 31 + RuntimeHelpers.GetHashCode(choices[i]);
            return h * 31 + active.Count;
        }
    }

    void RefreshJobs(PlayerState state)
    {
        int sig = JobsSig(state);
        if (sig != jobsSig)
        {
            jobsSig = sig;
            Empty(jobList);
            jobRefresh.Clear();
            sures.Clear();
            BuildJobs(state);
        }
        Refresh(jobRefresh);
    }

    void BuildJobs(PlayerState state)
    {
        int count = state.Jobs.Active.Count;
        jobCount.text = count + " / " + JobRules.MaxActive + " taken";
        jobCount.color = state.Jobs.IsFull ? Ui.Amber : Ui.Dim;
        for (int i = 0; i < state.Jobs.Choices.Count; i++) ChoiceCard(state, state.Jobs.Choices[i]);
        bool any = false;
        for (int i = 0; i < count; i++)
        {
            ActiveJob job = state.Jobs.Active[i];
            if (job.StationKey != stationKey) continue;
            if (!any) Heading("TAKEN");
            any = true;
            TakenCard(job);
        }
        Heading("OFFERS");
        foreach (JobOffer offer in QuestDesk.Offers(station))
            if (offer.Kind == JobKind.Chain) ChainCard(state, offer); else OfferCard(state, offer);
        BodyCard();
    }

    void Heading(string text) => Caption(Ui.Row(jobList, 18f, Clear, Clear), text, Ui.Dim).rectTransform.Stretch(4f, 0f, 4f, 0f);

    RectTransform Card(float tall, Color edge) => Ui.Row(jobList, tall, Ui.Card, edge);

    // Every card is 396 wide with its texts 12 in from the sides: 372.

    /// <summary>What a job pays; a blueprint can be clicked for its details.</summary>
    void PayLine(RectTransform card, float y, string pays, PartType? blueprint)
    {
        if (blueprint is PartType part)
        {
            Button link = NameLink(card, "Pays " + pays, part);
            ((RectTransform)link.transform).TopBand(12f, 12f, y, 22f);
            Ui.LabelOf(link).color = Ui.Gold;
            return;
        }
        Ui.Label(card, "Pays " + pays, 17f, Ui.Gold, UiWeight.SemiBold).rectTransform.TopBand(12f, 12f, y, 22f);
    }

    // ------------------------------------------------------------------ a chain's prize

    void ChoiceCard(PlayerState state, BlueprintChoice choice)
    {
        int all = state.ChoiceCredits(choice);
        RectTransform card = Card(60f + choice.Options.Length * 36f + (all > 0 ? 38f : 0f) + 6f, Ui.Gold);
        Caption(card, "CHAIN DONE  ·  " + choice.StationName.ToUpperInvariant(), Ui.Gold).rectTransform.TopBand(12f, 12f, 8f, 18f);
        Ui.Label(card, choice.Options.Length > 1 ? "Pick one blueprint" : "Take your blueprint", 20f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(12f, 12f, 27f, 26f);
        float y = 58f;
        foreach (PartType option in choice.Options)
        {
            PartType part = option;
            ((RectTransform)NameLink(card, part.Name, part).transform).TopBand(12f, 116f, y, 32f);
            bool owned = state.Blueprints.Has(part);
            ConfirmClick sure = null; // two clicks: the other two are gone
            Button pick = Act(card, owned ? "Owned" : "Pick", owned ? UiButton.Ghost : UiButton.Primary, () => sure.Click());
            sure = new ConfirmClick(pick, owned ? "Owned" : "Pick", () => QuestDesk.Choose(choice, part), null, 0f);
            pick.interactable = !owned;
            ((RectTransform)pick.transform).TopRight(12f, y + 1f, 96f, 30f);
            sures.Add(sure);
            y += 36f;
        }
        if (all > 0) ((RectTransform)Act(card, "Take " + Cr(all) + " instead", UiButton.Primary, () => QuestDesk.ChooseCredits(choice)).transform).TopRight(12f, y + 2f, 220f, 30f);
    }

    // ------------------------------------------------------------------ taken jobs

    void TakenCard(ActiveJob job)
    {
        bool clearing = job.Task == JobKind.Clearing, craft = job.Task == JobKind.Craft;
        RectTransform card = Card(clearing ? 152f : 174f, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.45f));
        string step = job.Steps != null ? "  ·  STEP " + (job.Step + 1) + " OF " + job.Steps.Length : "";
        Caption(card, QuestDesk.KindName(job.Kind) + step, Ui.Faint).rectTransform.TopBand(12f, 12f, 8f, 18f);
        Ui.Label(card, QuestDesk.Title(job, true), 19f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(12f, 12f, 26f, 26f);
        bool blueprint = !job.PaysPart && QuestDesk.State.Jobs.PaysInKind(job);
        PayLine(card, 52f, QuestDesk.RewardText(job), blueprint ? job.Blueprint : (PartType?)null);
        TMP_Text progress = Ui.Label(card, "", 16f, Ui.Text, UiWeight.SemiBold);
        progress.rectTransform.TopBand(12f, 12f, 74f, 22f);
        var bar = new Ui.Bar(card, false, false, 8f);
        bar.Track.TopBand(12f, 12f, 98f, 8f);

        float y = clearing ? 113f : 135f;
        TMP_Text why = null;
        Button act;
        if (clearing)
            act = Act(card, job.Shown ? "Hide bodies" : "Show bodies", job.Shown ? UiButton.ChipOn : UiButton.Normal, () =>
            {
                job.Shown = !job.Shown;
                Player.Active.Save();
            }, 16f);
        else
        {
            why = Ui.Label(card, "", 15f, Ui.Dim);
            why.rectTransform.TopBand(12f, 12f, 109f, 20f);
            act = Act(card, "Hand in", UiButton.Primary, () => QuestDesk.HandIn(job));
        }
        ((RectTransform)act.transform).TopLeft(12f, y, 110f, 30f);
        Button order = null;
        if (craft)
        {
            order = Act(card, "Order parts", UiButton.Normal, () => QuestDesk.OrderParts(job), 16f);
            ((RectTransform)order.transform).TopLeft(130f, y, 116f, 30f);
        }
        ConfirmClick sure = null; // two clicks: an abandoned job is gone
        Button abandon = Act(card, "Abandon", UiButton.Ghost, () => sure.Click(), 16f);
        sure = new ConfirmClick(abandon, "Abandon", () => QuestDesk.Abandon(job), null, 0f);
        ((RectTransform)abandon.transform).TopRight(8f, y, 100f, 30f);
        sures.Add(sure);

        jobRefresh.Add(() =>
        {
            bar.Show(job.Progress, 0f, job.Total, job.Total, craft || clearing ? Ui.Accent : Ui.Good);
            if (clearing) { Put(progress, job.Gone + " / " + job.Bodies.Count + " cleared"); return; }
            Put(progress, craft ? job.Made + " built, " + Ui.Num(job.Delivered) + " / " + job.Goal + " handed in" : Ui.Num(job.Delivered) + " / " + N(job.Goal) + " Mass handed in");
            bool can = QuestDesk.CanHandIn(job, out string text);
            Put(why, text);
            why.color = can ? Ui.Good : Ui.Dim;
            act.interactable = can;
            if (order != null) order.interactable = job.Made < job.Goal;
        });
    }

    // ------------------------------------------------------------------ offers

    void AcceptButton(PlayerState state, RectTransform card, JobOffer offer)
    {
        Button accept = Act(card, "Accept", UiButton.Primary, () => QuestDesk.Accept(station, offer));
        ((RectTransform)accept.transform).TopRight(10f, 8f, 100f, 30f);
        accept.interactable = !state.Jobs.IsFull;
        GuideTag.Set(accept, offer.Kind == JobKind.Clearing ? FirstHourGuide.EasyJobKey : FirstHourGuide.JobKey);
    }

    void OfferCard(PlayerState state, JobOffer offer)
    {
        bool craft = offer.Kind == JobKind.Craft; // its rule takes two lines
        string rule = craft ? QuestDesk.CraftRule : offer.Kind == JobKind.Clearing ? "Pays when the last is gone" : null;
        RectTransform card = Card(craft ? 134f : rule != null ? 114f : 96f, Ui.CardEdge);
        Caption(card, QuestDesk.KindName(offer.Kind), Ui.Faint).rectTransform.TopBand(12f, 120f, 12f, 18f);
        AcceptButton(state, card, offer);
        Ui.Label(card, QuestDesk.Title(offer, true), 19f, Ui.Text, UiWeight.Bold).rectTransform.TopBand(12f, 12f, 40f, 26f);
        PayLine(card, 66f, QuestDesk.RewardText(offer), offer.PaysBlueprint ? offer.Blueprint : (PartType?)null);
        if (rule != null) (craft ? Ui.Para(card, rule, 15f, Ui.Dim) : Ui.Label(card, rule, 15f, Ui.Dim)).rectTransform.TopBand(12f, 12f, 87f, craft ? 40f : 20f);
    }

    /// <summary>A chain: its steps with what each pays, then the blueprints to pick from at the end.</summary>
    void ChainCard(PlayerState state, JobOffer offer)
    {
        float prizes = 44f + offer.Steps.Length * 23f + 4f;
        RectTransform card = Card(prizes + 20f + offer.Choices.Length * 25f + 8f, new Color(Ui.Gold.r, Ui.Gold.g, Ui.Gold.b, 0.5f));
        Caption(card, QuestDesk.KindName(offer.Kind), Ui.Gold).rectTransform.TopBand(12f, 120f, 12f, 18f);
        AcceptButton(state, card, offer);
        for (int i = 0; i < offer.Steps.Length; i++)
        {
            float y = 44f + i * 23f;
            Ui.Label(card, Ui.Colored((i + 1) + "  ", Ui.HexAccent) + QuestDesk.StepTitle(offer.Steps[i], true), 16f, Ui.Text, UiWeight.SemiBold).rectTransform.TopBand(12f, 100f, y, 22f);
            Ui.Label(card, Cr(offer.Steps[i].Reward), 16f, Ui.Gold, UiWeight.SemiBold, TextAlignmentOptions.MidlineRight).rectTransform.TopRight(12f, y, 84f, 22f);
        }
        Caption(card, offer.Choices.Length > 1 ? "THEN PICK ONE BLUEPRINT" : "THEN THE BLUEPRINT", Ui.Faint).rectTransform.TopBand(12f, 12f, prizes, 18f);
        for (int i = 0; i < offer.Choices.Length; i++)
            ((RectTransform)NameLink(card, offer.Choices[i].Name, offer.Choices[i]).transform).TopBand(12f, 12f, prizes + 20f + i * 25f, 24f);
    }

    /// <summary>The station's Body request: always on, nothing to accept.</summary>
    void BodyCard()
    {
        RectTransform card = Card(84f, Ui.CardEdge);
        Caption(card, QuestDesk.KindName(JobKind.Body) + "  ·  ALWAYS ON", Ui.Faint).rectTransform.TopBand(12f, 12f, 8f, 18f);
        BodyRequest request = station.Request;
        string text = request == null ? "No body surveyed here yet" : "A body of " + N(request.MinMass) + " Mass or more, with " + Coloured(request.Wanted);
        Ui.Label(card, text, 18f, request == null ? Ui.Dim : Ui.Text, UiWeight.Bold).rectTransform.TopBand(12f, 12f, 27f, 26f);
        PayLine(card, 54f, station.BodyPayText, null);
    }
}
