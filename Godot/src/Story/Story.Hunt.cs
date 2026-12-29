using SpiderBrowser.Player;
using System;

namespace SpiderBrowser.Story;

public partial class Story
{
    private const string Hunt = "VMG_HOT_PURSUIT", Blast = "A_CAR_HAS_EXPLODED", Begins = "run_hot_pursuit()", Awaits = "hot_pursuit_checker()", Highest = "gv_hot_pursuit_best_score";
    private HeroRole? _hunted;
    private float _venoms;
    private bool _calms;

    internal bool Hunts => _city.Role.Stalked && (Var("g_enable_hot_pursuit") != 0f || On(Hunt));
    private bool Beastly => _city.IsVenom || Hunts;

    private void Provoked()
    {
        if (_arena == null || !Finished) return;
        if (_missions.Active || !(_city.Leads ? _city.Role == HeroRole.Venom || _city.Role.Massive || _city.Role == HeroRole.Beetle || _city.Role == HeroRole.Electro || _city.Role == HeroRole.Boomerang : _city.IsVenom || _city.Role.Stalked)) _machine.Unwatch(Blast, Begins);
        else if (!_machine.Watches(Blast, Begins) && !_machine.Runs([Begins])) _machine.Perform(_arena, Awaits);
    }

    private static string RecordOf(HeroRole who) => "HOT_PURSUIT_" + who.Name.ToUpperInvariant();

    private void HuntBegins(Mission mission)
    {
        if (!mission.Script.Equals(Hunt, StringComparison.OrdinalIgnoreCase)) return;
        _hunted = _city.Role;
        if (_hunted == HeroRole.Venom) return;
        _venoms = Var(Highest);
        SetVar(Highest, Fact(RecordOf(_hunted)));
    }

    private void HuntEnds()
    {
        if (_hunted is not { } who) return;
        (_hunted, _calms) = (null, who.Stalked);
        if (who == HeroRole.Venom) return;
        _facts[RecordOf(who)] = Var(Highest);
        SetVar(Highest, _venoms);
    }

    private void Calms()
    {
        if (!_calms || Var("g_enable_hot_pursuit") != 0f) return;
        _calms = false;
        if (_city.Role.Stalked && Finished) SetVar("g_enable_sh", 1f);
    }

    private void Keeps(SavedGame game)
    {
        if (_hunted is not { } who || who == HeroRole.Venom) return;
        game.Facts[RecordOf(who)] = Var(Highest);
        game.Cells[Highest] = [BitConverter.SingleToInt32Bits(_venoms)];
    }
}
