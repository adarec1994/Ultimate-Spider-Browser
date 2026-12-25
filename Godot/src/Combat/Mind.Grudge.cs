using System;

namespace SpiderBrowser.Combat;

internal sealed partial class Mind
{
    private sealed class Grudge(Brawler body)
    {
        private readonly float[] _left = [body.Health.Points, body.Health.Points], _limits = [1f, 1f];

        public void Minds(MindState state)
        {
            if (state.Number("reset_retaliation") != 0f)
            {
                (_limits[0], _limits[1]) = (1f, 1f);
                Forgives(0);
            }
            for (int i = 0; i < _limits.Length; ++i) _limits[i] = state.Number($"retaliate_{i + 1}_trigger", _limits[i]);
        }

        public bool Due(int which) => _left[which] - body.Health.Points >= _limits[which] * body.Health.Most;

        public void Forgives(int from)
        {
            for (int i = Math.Max(0, from); i < _left.Length; ++i) _left[i] = body.Health.Points;
        }
    }

    private Grudge? Resents => _beetle?.Grudge ?? _carnage?.Grudge;
}
