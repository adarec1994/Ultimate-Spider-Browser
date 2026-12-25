using Godot;
using SpiderBrowser.Combat;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private sealed class Back(StoryPerson beast, string bone) : ICarDeck
    {
        public bool Lost;
        public StoryPerson Beast => beast;
        public Saddle Saddle => Saddle.Rhino;
        public bool Guarded { get; set; }
        public bool Usable => !Lost && beast.Valid && !beast.Fight.Beaten;
        public Vector3 Velocity => Vector3.Zero;
        public Rid Body => default;
        public Vector3? Heart => beast.Valid ? GameSpace.ToGodot(beast.Person.Position) : null;

        public Transform3D Spot(bool bonnet)
        {
            var pose = beast.Valid ? beast.Person.Body.Bone(bone) ?? GameSpace.ToGodot(beast.Pose) : Transform3D.Identity;
            return pose.Orthonormalized();
        }

        public void Pound(float damage)
        {
            if (beast.Valid) beast.Person.Hit(new Blow(damage, Combat.Harm.Directed, beast.Forward, ByHero: true));
        }
    }

    private Back? _back;

    private void Climb(StoryPerson beast, Interaction what)
    {
        if (_hero.Player is not { CanMount: true } hero || _back != null) return;
        _machine.Raise("entity::ATTACH_PRE_ANIMS_PHASE", beast);
        _back = new Back(beast, what.File.Bone);
        hero.Mount(_back, false);
        beast.Fight.Ridden = true;
        _machine.Raise("entity::ATTACH_PRE_INTERACT_PHASE", beast);
        _machine.Raise("entity::ATTACH_INTERACT_PHASE", beast);
    }

    private void HoldOn()
    {
        if (_back is not { } back) return;
        if (back.Usable && _hero.Player is { Mounted: true }) return;
        if (_hero.Player is { Mounted: true } hero) hero.LetGo();
        _back = null;
        if (back.Beast.Gone) return;
        back.Beast.Fight.Ridden = false;
        _machine.Raise("entity::ATTACH_POST_INTERACT_PHASE", back.Beast);
    }

    private void Shaken(StoryPerson beast, string signal)
    {
        if (_back is not { } back || back.Beast != beast) return;
        if (signal == "ATTACK" && beast.Fight.Shows("Back_Body_Slam")) back.Guarded = true;
        if (signal != "ANIM_ACTION" || _hero.Player is not { Mounted: true } hero) return;
        back.Lost = true;
        hero.Suffer(new Blow(0f, Combat.Harm.Forced, GameSpace.ToGodot(-beast.Forward), "Car_Combat_Damage_Physics"));
    }

    private sealed class Errand(Story story, StoryPerson who, Interactable board, Interaction what) : IChore
    {
        private Interplay? _play;
        public Vector3 Place => board.Owner.Place;
        public bool Ready => what.Enabled && board.Owner.Valid && what.Reaches(board.Owner, who.Place) && !story._plays.Exists(p => p.Target == board.Owner);

        public void Begin()
        {
            story.Begin(who, board, what);
            _play = story._plays.Find(p => p.Doer == who && p.Busy);
            who.Fight.Toils = _play != null;
        }

        public bool? Result => _play == null ? false : _play.Part == Part.Over ? _play.Won : null;
    }

    private IChore? ChoreOf(StoryPerson who, string thing)
    {
        if (thing == "")
            return (from b in _boards
                    where b.Key.Valid && b.Key != who
                    from what in b.Value.Interactions
                    where what.Button == Interaction.Forced && new Errand(this, who, b.Value, what) is { Ready: true }
                    orderby b.Key.Place.DistanceSquaredTo(who.Place)
                    select new Errand(this, who, b.Value, what)).FirstOrDefault();
        foreach (var (owner, board) in _boards)
            if (owner.Valid && owner.Name.Equals(thing, StringComparison.OrdinalIgnoreCase) && board.Interactions.Find(i => i.Only.Contains(who)) is { } what) return new Errand(this, who, board, what);
        return null;
    }

    private void Hurl(string name, Vector3 speed, float gravity, float stray)
    {
        if (FindEntity(name) is { Valid: true } thing) Start(thing, speed, gravity, stray);
    }
}
