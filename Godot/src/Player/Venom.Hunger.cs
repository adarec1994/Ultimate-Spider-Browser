using System;

namespace SpiderBrowser.Player;

public partial class Venom
{
    private const float Least = 0.2f, Pleading = 0.33f, Complaining = 0.5f, Easy = 0.75f, HintTime = 5f, ComplaintPause = 10f;
    private const int FeedHint = 515;
    private float _hunger = 1f, _hintPause, _complaintPause;
    private int _hints;

    private protected virtual bool Starves => City is { VenomHungers: true, Story: null };

    private void HungerStep(float dt)
    {
        if (!Starves || Down) return;
        var city = City!;
        _hintPause -= dt;
        _complaintPause -= dt;
        if ((_hunger -= dt) > 0f) return;
        float most = Health.Most;
        if (!Feeding && _meal == null)
        {
            if (Health.Points > Least * most) Health.Set(Health.Points - 1f);
            if (Health.Points < Pleading * most && _hintPause <= 0f)
            {
                city.Hud?.Say(city.Hud.Words(FeedHint, "FEED ON PEOPLE!"), HintTime);
                _hintPause = 15f + 3f * _hints++;
            }
            if (Health.Points < Complaining * most && _complaintPause <= 0f)
            {
                Sounds?.Say("hungry", "2", "1");
                _complaintPause = ComplaintPause;
            }
        }
        _hunger = Health.Points > Easy * most ? 1f : Health.Points > Complaining * most ? 2f : 3f;
    }

    protected override void HardLanding(float drop) { }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        Dine((float)delta);
        HungerStep((float)delta);
    }
}
