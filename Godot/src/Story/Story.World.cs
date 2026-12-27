using Godot;
using SpiderBrowser.Models;
using SpiderBrowser.Player;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SpiderBrowser.Story;

public partial class Story
{
    private static readonly CityWorld.SkyType[] Skies = [CityWorld.SkyType.Day, CityWorld.SkyType.Night, CityWorld.SkyType.Rainy, CityWorld.SkyType.Sunset];
    private readonly Dictionary<string, StoryDistrict> _districts = new(StringComparer.OrdinalIgnoreCase);

    internal StoryDistrict? District(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (!_districts.TryGetValue(name, out var district))
            _districts[name] = district = new StoryDistrict { Name = name.ToUpperInvariant(), Id = _hoods?.Index(name) ?? -1 };
        return district;
    }

    private void AddWorld()
    {
        var add = _library.Add;
        var wait = _library.Wait;

        wait("wait_frame()", c => !c.First);
        wait("delay(num)", c =>
        {
            if (c.First)
            {
                c.Memory = 0f;
                return false;
            }
            float passed = (c.Memory is float time ? time : 0f) + _machine.Step;
            c.Memory = passed;
            return passed >= c.Number();
        });
        add("get_time_inc()", c => c.Return(_machine.Step));
        add("get_time_of_day()", c => c.Return(Array.IndexOf(Skies, _city.Sky)));
        add("set_time_of_day(num)", c => _city.SetTimeOfDay(Skies[Math.Clamp(c.Whole(), 0, 3)],
            c.Thread.Calls.Any(f => f.Code.Name.Contains("prepare_open_city_vars", StringComparison.OrdinalIgnoreCase))));
        add("critical_section.critical_section(num)", c => c.Return(0));
        add("trace(str)", c => c.Text());
        add("get_ini_flag(str)", c => c.Return(c.Text() == "FORCE_PROGRESSION"));
        add("get_platform()", c => c.Return(3f));
        add("get_pack_size(str)", c => c.Return(0f));
        add("get_available_stack_size()", c => c.Return(1e9f));

        add("district.district(str)", c => c.ReturnThing(District(c.Text())));
        add("district.district(num)", c => c.ReturnThing(District(_hoods?.Name(c.Whole()))));
        add("district_id(str)", c => c.Return(District(c.Text())?.Id ?? -1f));
        add("district.get_id()", c => c.Return(c.Thing<StoryDistrict>()?.Id ?? -1f));
        add("district.get_neighborhood()", c => c.Return((float)Neighborhoods.Of(c.Thing<StoryDistrict>()?.Name)));
        add("district.set_variant(num)", c =>
        {
            if (c.Thing<StoryDistrict>() is not { } district) return;
            _city.SetLook(district.Name, district.Variant = c.Whole());
            foreach (var far in _entities.FindAll(e => e.Standing && e.Valid && !_city.Here(e.Body!)))
            {
                _entities.Remove(far);
                Retire(far);
            }
        });
        wait("district.wait_for_load()", _ => true);
        add("district.is_loaded()", c => c.Return(true));
        add("is_district_loaded(num)", c => c.Return(true));
        foreach (string nothing in new[] { "district.lock()", "district.unlock()", "district.purge()", "lock_district(num)", "unlock_district(num)", "purge_district(num)", "lock_all_districts()",
            "unlock_all_exterior_districts()" }) add(nothing, _ => { });
        add("find_district_for_point(vector3d)", c => c.ReturnThing(District(_hoods?.NameAt(c.Point()) ?? "FM")));
        add("get_neighborhood_name(num)", c => c.Return(((Neighborhood)c.Whole()).ToString().ToUpperInvariant()));
        wait("wait_for_streamer_to_reach_equilibrium()", c => !c.First);
        add("is_point_under_water(vector3d)", c =>
        {
            var at = GameSpace.ToGodot(c.Point());
            c.Return(_city.IsWater(at));
        });

        bool Ready(string name) => _packs.Contains(name) && (Pack(name) is not { } home || _city.Life?.WaitingForPeople(home) != true);

        wait("push_pack(str)", c =>
        {
            string pack = c.Text().ToUpperInvariant();
            if (_packs.Contains(pack)) return Ready(pack);
            _packs.Add(pack);
            _bringers[pack] = c.Thread.Instance.Module;
            if (Pack(pack) is { } file) _city.Life?.PreparePeople(file);
            return false;
        });
        wait("pop_pack(str)", c =>
        {
            string name = c.Text().ToUpperInvariant();
            if (!_packs.Remove(name)) return true;
            var pack = Pack(name);
            if (pack != null)
            {
                _city.Life?.ReleasePeople(pack);
                foreach (var entity in _entities.Where(e => e.Valid && e.Home == pack).ToArray()) entity.Destroy();
            }
            return false;
        });
        wait("push_pack_into_district_slot(str)", c => !c.First);
        add("is_pack_pushed(str)", c => c.Return(Ready(c.Text().ToUpperInvariant())));

        add("hero()", c => c.ReturnThing(_hero.Valid ? _hero : null));
        add("hero_exists()", c => c.Return(_hero.Valid));
        add("is_hero_spidey()", c => c.Return(HeroKind == 1));
        add("is_hero_venom()", c => c.Return(_city.IsVenom));
        add("is_hero_peter_parker()", c => c.Return(HeroKind == 3));
        wait("swap_hero_costume(str)", c =>
        {
            if (!c.First) return true;
            string name = c.Text();
            DressAs(name);
            return false;
        });
        add("malor(vector3d,num)", c =>
        {
            var to = c.Point();
            bool ground = c.Flag();
            _city.Teleport(GameSpace.ToGodot(to), ground);
        });
        add("enable_controls(num)", c => SpiderMan.Deaf = !c.Flag());
        add("clear_controls()", _ => _hero.Player?.ClearInput());
        add("freeze_hero(num)", c =>
        {
            bool frozen = c.Flag();
            if (_hero.Player is { } player) player.Frozen = frozen;
        });
        add("exit_water(entity)", _ => _hero.Player?.LeaveWater());
        add("turn_on_hero_health(num,entity)", c => _city.ShowHealth(c.Whole()));
        add("turn_off_hero_health()", _ => _city.ShowHealth(-1));
        add("spiderman_is_on_ground()", c => c.Return(_hero.Player?.IsOnFloor() == true));
        add("spiderman_is_on_wall()", c => c.Return(_hero.Player is { } player && player.Wall != Vector3.Zero));
        add("spiderman_is_crawling()", c => c.Return(_hero.Player is { } player && player.Wall != Vector3.Zero));
        add("spiderman_is_swinging()", c => c.Return(_hero.Player?.Swinging == true));
        add("spiderman_is_running()", c => c.Return(_hero.Player is { } player && player.IsOnFloor() && player.Velocity.Length() > 4f));
        add("spiderman_is_jumping()", c => c.Return(_hero.Player is { } player && !player.IsOnFloor() && !player.Swinging && player.Wall == Vector3.Zero));
        add("spiderman_set_spidey_sense_level(num)", c => _hero.Player?.Senses?.Warn(c.Number()));
        add("vibrate_controller(num,num)", c =>
        {
            float strength = Math.Clamp(c.Number(), 0f, 1f);
            SpiderBrowser.Player.Pads.Shake(strength, strength, Math.Clamp(c.Number(), 0f, 5f));
        });
        add("stop_vibration()", _ => SpiderBrowser.Player.Pads.Still());
        add("set_vibration_resume(num)", c => c.Number());

        add("chase_cam()", c => c.ReturnThing(Camera()));
        add("spiderman_camera_autocorrect(num)", _ => _hero.Player?.SwingIn());
        add("spiderman_camera_enable_lookaround(num)", c =>
        {
            bool on = c.Flag();
            if (_hero.Player is { } player) player.LooksAround = on;
        });
        add("spiderman_camera_enable_combat(num)", c =>
        {
            bool on = c.Flag();
            if (_hero.Player is { } player) player.FacesFoes = on;
        });
        add("spiderman_camera_set_hero_underwater(num)", c =>
        {
            bool on = c.Flag();
            if (_hero.Player is { } player) player.Underwater = on;
        });
        add("spiderman_camera_set_fixedstatic(vector3d,vector3d)", c =>
        {
            Vector3 from = GameSpace.ToGodot(c.Point()), at = GameSpace.ToGodot(c.Point());
            if (_hero.Player is { } player) player.FixedView = (from, at);
        });
        add("spiderman_camera_clear_fixedstatic()", _ =>
        {
            if (_hero.Player is { } player) player.FixedView = null;
        });
        add("spiderman_camera_set_follow(entity)", c => Shadowed = c.Thing<StoryEntity>());
        add("spiderman_camera_add_shake(num,num,num)", c => _hero.Player?.Shake(c.Number(), c.Number(), c.Number()));
        add("get_current_view_cam_pos()", c => c.Return(Camera()?.Place ?? Vector3.Zero));
        add("get_current_view_cam_z_facing()", c => c.Return(Camera()?.Forward ?? Vector3.Back));

        add("enable_traffic(num)", c => _city.Life?.EnableTraffic(c.Flag()));
        add("enable_civilians(num)", c => _city.Life?.EnableCivilians(c.Flag()));
        add("set_traffic_density(num)", c => _city.Life?.SetTrafficDensity(c.Number()));
        add("set_parking_density(num)", c => _city.Life?.SetParkingDensity(c.Number()));
        add("set_traffic_model_usage(num,num)", c => _city.Life?.SetTrafficModelUsage(c.Whole(), c.Number()));
        add("clear_traffic_within_radius(vector3d,num)", c => _city.Life?.ClearTrafficWithinRadius(GameSpace.ToGodot(c.Point()), c.Number()));
        add("clear_civilians_within_radius(vector3d,num)", c => _city.Life?.ClearCiviliansWithinRadius(GameSpace.ToGodot(c.Point()), c.Number()));
        add("add_civilian_info(vector3d,num,num,num)", c => c.Return(_city.Life?.AddCivilianInfo(GameSpace.ToGodot(c.Point()), c.Whole(), c.Number(), c.Number()) ?? -1f));
        add("remove_civilian_info(num)", c => c.Return(_city.Life?.RemoveCivilianInfo(c.Whole()) ?? 0f));
        add("add_civilian_info_entity(entity,num,num,num)", c => c.Return(c.Thing<StoryEntity>() is { Valid: true } entity
            ? _city.Life?.AddCivilianInfoEntity(entity.Body!, c.Whole(), c.Number(), c.Number()) ?? -1f : -1f));
        add("remove_civilian_info_entity(entity,num)", c => c.Return(c.Thing<StoryEntity>() is { Valid: true } entity
            ? _city.Life?.RemoveCivilianInfoEntity(entity.Body!, c.Whole()) ?? 0f : 0f));

        add("is_mission_active()", c => c.Return(_missions.Active));
        add("is_mission_loading()", c => c.Return(_missions.Loading));
        add("lock_mission_manager(num)", c => _missions.Locked = c.Flag());
        add("unload_script()", _ => _missions.Stop());
        add("get_mission_key_position()", c => c.Return(_missions.Current?.Place ?? Vector3.Zero));
        add("get_mission_key_posfacing3d()", c =>
        {
            var pose = _missions.Current?.Pose ?? Transform3D.Identity;
            c.Return(pose.Origin);
            c.Return(-MathF.Atan2(pose.Basis.Z.X, pose.Basis.Z.Z));
        });
        add("set_mission_key_pos_facing(vector3d,vector3d)", c =>
        {
            var at = c.Point();
            if (_missions.Current is { } mission) mission.Pose = new Transform3D(StoryEntity.Facing(c.Point()), at);
        });
        add("get_mission_marker(num)", c => c.Return(_missions.Current?.Marker(c.Whole()) ?? Vector3.Zero));
        add("get_mission_strings()", c => c.ReturnThing(_missions.Current?.Strings));
        add("initialize_encounter_object()", c => _missions.Fill(c.Thread.Instance.Module, c.Thread.Code!.Owner));

        add("enable_tokens_of_type(num,num)", c => _city.Tokens?.Enable(c.Whole(), c.Flag()));
        add("get_token_index_from_id(num,num)", c => c.Return(_city.Tokens?.IndexOf(c.Whole(), c.Whole()) ?? -1f));

        add("set_game_info_num(str,num)", c =>
        {
            string name = c.Text();
            float value = c.Number();
            _facts[name] = value;
            if (name == "SWING_SPEED") _city.SwingLevel = (int)value;
        });
        add("get_game_info_num(str)", c => c.Return(Fact(c.Text())));
    }

    private readonly List<string> _packs = [];
    private readonly Dictionary<string, ScriptModule> _bringers = [];
    private StoryEntity? _camera;

    private StoryEntity? Camera()
    {
        if (GetViewport()?.GetCamera3D() is not { } camera) return null;
        if (_camera?.Body != camera)
        {
            if (_camera != null) _machine.Forget(_camera);
            _camera = new StoryEntity { Name = "CHASE_CAM", Body = camera };
        }
        return _camera;
    }

    internal void TokenFound(int type, int index, int total, string name)
    {
        SetVar("gv_token_collected", 1f, index);
        SetVar("gv_token_tally", Var("gv_token_tally", type) + 1f, type);
        Changed();
        Tell("on_token_pickup(entity,num,num,num,str)", 0, I(type), I(Var("gv_token_tally", type)), I(total), _machine.TextId(name));
    }

    internal void TokenEntered(int type, int id, string name)
    {
        string? handler = type switch
        {
            4 => "on_trick_race_enter(entity,num,str)", 5 => "on_venom_race_enter(entity,num,str)", 6 => "on_combat_tour_enter(entity,num,str)", 8 => "on_storm_race_enter(entity,num,str)", _ => null
        };
        if (handler != null) Tell(handler, 0, I(id), _machine.TextId(name));
    }

    internal void TokenLeft() => Tell("left_token_trigger()");

    private static int I(float value) => BitConverter.SingleToInt32Bits(value);
    public bool Run(string function, float[] numbers) =>
        _missions.Current?.Module is { } mission && _machine.Invoke(mission, function, Array.ConvertAll(numbers, I)) || Tell(function, Array.ConvertAll(numbers, I));

    internal bool Tell(string function, params int[] arguments) => _arena != null && _machine.Invoke(_arena, function, arguments);

    public bool ToggleHero() => Tell("toggle_hero()");
    public bool Wear(string costume) => Tell("set_hero_costume(str)", _machine.TextId(costume.ToLowerInvariant()));
    public void Abort() => Tell("progression_mission_aborted()");
}
