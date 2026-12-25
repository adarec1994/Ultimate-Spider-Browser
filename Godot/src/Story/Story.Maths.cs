using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Story;

public partial class Story
{
    private void AddMaths()
    {
        var add = _library.Add;
        add("random(num)", c => c.Return((float)Math.Floor(_random.NextDouble() * Math.Max(0, c.Whole()))));
        add("float_random(num)", c => c.Return((float)_random.NextDouble() * c.Number()));
        add("sin(num)", c => c.Return(MathF.Sin(c.Number())));
        add("cos(num)", c => c.Return(MathF.Cos(c.Number())));
        add("greater_than_or_equal_rounded(num,num)", c => c.Return(MathF.Round(c.Number(), 2) >= MathF.Round(c.Number(), 2)));
        add("has_substring(str,str)", c => c.Return(c.Text().Contains(c.Text(), StringComparison.OrdinalIgnoreCase)));

        add("vector3d.vector3d(num,num,num)", c => c.Return(c.Point()));
        add("vector3d.x()", c => c.Return(c.Point().X));
        add("vector3d.y()", c => c.Return(c.Point().Y));
        add("vector3d.z()", c => c.Return(c.Point().Z));
        add("vector3d.length()", c => c.Return(c.Point().Length()));
        add("vector3d.length2()", c => c.Return(c.Point().LengthSquared()));
        add("vector3d.xz_norm()", c => c.Return((c.Point() * new Vector3(1f, 0f, 1f)).Length()));
        add("vector3d.operator+(vector3d)", c => c.Return(c.Point() + c.Point()));
        add("vector3d.operator-(vector3d)", c =>
        {
            var left = c.Point();
            c.Return(left - c.Point());
        });
        add("vector3d.operator*(num)", c => c.Return(c.Point() * c.Number()));
        add("vector3d.operator/(num)", c =>
        {
            var left = c.Point();
            float by = c.Number();
            c.Return(by == 0f ? Vector3.Zero : left / by);
        });
        add("vector3d.operator==(vector3d)", c => c.Return(c.Point() == c.Point()));
        add("vector3d.operator!=(vector3d)", c => c.Return(c.Point() != c.Point()));
        add("normal(vector3d)", c => c.Return(c.Point().Normalized()));
        add("dot(vector3d,vector3d)", c => c.Return(c.Point().Dot(c.Point())));
        add("cross(vector3d,vector3d)", c =>
        {
            var left = c.Point();
            c.Return(left.Cross(c.Point()));
        });
        add("distance3d(vector3d,vector3d)", c =>
        {
            Vector3 left = c.Point(), right = c.Point();
            c.Return(Reach(left, right));
        });
        add("angle_between(vector3d,vector3d)", c =>
        {
            Vector3 left = c.Point(), right = c.Point();
            c.Return(left.IsZeroApprox() || right.IsZeroApprox() ? 0f : left.AngleTo(right));
        });

        add("posfacing3d.posfacing3d(num,num,num,num)", c =>
        {
            c.Return(c.Point());
            c.Return(c.Number());
        });
        add("posfacing3d.get_position()", c => c.Return(c.Point()));
        add("posfacing3d.get_facing()", c =>
        {
            c.Point();
            var (sin, cos) = MathF.SinCos(c.Number());
            c.Return(new Vector3(sin, 0f, cos));
        });

        add("string_hash.string_hash(str)", c => c.Return(HashOf(c.Text())));
        add("string_hash.operator==(string_hash)", c => c.Return(c.Raw() == c.Raw()));
        add("string_hash.operator==(str)", c => c.Return(c.Raw() == HashOf(c.Text())));

        add("create_entity_list()", c => c.ReturnThing(new StoryList<StoryEntity?>()));
        add("destroy_entity_list(entity_list)", c =>
        {
            if (c.Thing() is { } list) _machine.Forget(list);
        });
        add("entity_list.add(entity)", c => c.Thing<StoryList<StoryEntity?>>()?.Items.Add(c.Thing<StoryEntity>()));
        add("entity_list.remove(entity)", c =>
        {
            var list = c.Thing<StoryList<StoryEntity?>>();
            var gone = c.Thing<StoryEntity>();
            list?.Items.Remove(gone);
        });
        add("entity_list.size()", c => c.Return(Count(c.Thing<StoryList<StoryEntity?>>())));
        add("entity_list.get_index(num)", c => c.ReturnThing(Item(c.Thing<StoryList<StoryEntity?>>(), c.Whole())));
        add("entity_list.begin()", c => Along(c, c.Thing(), 0));
        add("entity_list_iterator.get_entity()", c => c.ReturnThing(Item(c.Thing<StoryList<StoryEntity?>>(), c.Raw())));
        add("entity_list_iterator.operator++()", c => Along(c, c.Thing(), c.Raw() + 1));
        static void Along(ScriptCall c, object? list, int at)
        {
            c.ReturnThing(list);
            c.Return(at);
            c.Return(0);
        }

        add("create_num_list()", c => c.ReturnThing(new StoryList<float>()));
        add("num_list.add(num)", c => c.Thing<StoryList<float>>()?.Items.Add(c.Number()));
        add("num_list.remove(num)", c =>
        {
            var list = c.Thing<StoryList<float>>();
            float gone = c.Number();
            list?.Items.Remove(gone);
        });
        add("num_list.size()", c => c.Return(Count(c.Thing<StoryList<float>>())));
        add("num_list.get_index(num)", c => c.Return(Item(c.Thing<StoryList<float>>(), c.Whole())));
        add("create_vector3d_list()", c => c.ReturnThing(new StoryList<Vector3>()));
        add("destroy_vector3d_list(vector3d_list)", c =>
        {
            if (c.Thing() is { } list) _machine.Forget(list);
        });
        add("vector3d_list.add(vector3d)", c =>
        {
            var list = c.Thing<StoryList<Vector3>>();
            list?.Items.Add(c.Point());
        });
        add("vector3d_list.size()", c => c.Return(Count(c.Thing<StoryList<Vector3>>())));
        add("vector3d_list.get_index(num)", c => c.Return(Item(c.Thing<StoryList<Vector3>>(), c.Whole())));
        add("str_list.get_index(num)", c => c.Return(Item(c.Thing<StoryList<string>>(), c.Whole()) ?? ""));
    }

    private static int HashOf(string text) => unchecked((int)GameAssets.Hash(text));
    private static float Count<T>(StoryList<T>? list) => list?.Items.Count ?? 0;
    private static T? Item<T>(StoryList<T>? list, int index) => list != null && index >= 0 && index < list.Items.Count ? list.Items[index] : default;
}
