using ECommons.Hooks.ActionEffectTypes;
using RaidsRewritten.Utility;

namespace RaidsRewritten.Scripts.Encounters.TEA;

public class EarlyAccessNotes : Mechanic
{
    private const uint DivineJudgmentActionId = 18554;

    public override void OnActionEffectEvent(ActionEffectSet set)
    {
        if (set.Action == null || set.Source == null) { return; }

        if (set.Action.Value.RowId == DivineJudgmentActionId)
        {
            PrintMessage();
        }
    }

    public override void DebugSimulate()
    {
        PrintMessage();
    }

    private void PrintMessage()
    {
        var msg = "Congratulations for making it to the end of TEA Rewritten early access! Everything past here is unfinished.";
        Dalamud.ToastGui.ShowNormal(msg);
        Dalamud.ChatGui.PrintSystemMessage(msg);
    }
}
