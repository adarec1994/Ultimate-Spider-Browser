using Godot;
using SpiderBrowser.Models;
using System;
using System.Collections.Generic;

namespace SpiderBrowser.Traffic;

public partial class CityLife
{
    private const int ParkingClass = 17, MarkerSize = 192, MarkerPose = 112;
    private float ParkRange => 70f * Reach;
    private List<(Vector3 Position, Vector3 Forward)> _parking = [];
    public int ParkingSpots => _parking.Count;

    private static List<(Vector3 Position, Vector3 Forward)> FindParking(byte[][] scenes)
    {
        var places = new List<(Vector3, Vector3)>();
        foreach (byte[] data in scenes)
        {
            uint Word(int at) => BitConverter.ToUInt32(data, at);
            bool parking = false;
            for (int p = 0; p <= data.Length - MarkerSize; p += 4)
            {
                if (Word(p) >> 16 == 0x7BAD && Word(p + 4) >> 24 == 0x40)
                {
                    parking = Word(p + 8) == MarkerSize && Word(p + 12) == ParkingClass;
                    continue;
                }
                if (!parking || Word(p) != 0x7ACE5BAD) continue;
                Vector3 Row(int r)
                {
                    int at = p + MarkerPose + 16 * r;
                    return new(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
                }
                Vector3 forward = Row(2), position = Row(3);
                if (position.IsFinite() && Math.Abs(forward.LengthSquared() - 1f) < 0.01f) places.Add((position, forward));
            }
        }
        return places;
    }

    private bool Park(Ride ride)
    {
        if (ParkingDensity * TrafficDensity * CarPool * Crowd <= ParkedCars) return false;
        int best = -1;
        float nearest = ParkRange * ParkRange;
        for (int i = 0; i < _parking.Count; ++i)
        {
            float distance = Flat(_parking[i].Position - _eye);
            if (distance >= nearest || _taken.Contains(_parking[i].Position)) continue;
            (nearest, best) = (distance, i);
        }
        if (best < 0 || (nearest < 2500f * Reach * Reach && Ahead(_parking[best].Position))) return false;
        var (position, forward) = _parking[best];
        _taken.Add(position);
        ride.Spot = position;
        ride.View.Restyle(_random);
        ride.Car.Park(position, forward, _hitPoints);
        return true;
    }

    private bool Ahead(Vector3 point)
    {
        var way = GetViewport().GetCamera3D() is { } camera && GameSpace.ToGodot(camera.GlobalPosition).IsEqualApprox(_eye) ? GameSpace.ToGodot(-camera.GlobalBasis.Z) : _look;
        return (point - _eye).Dot(way) > 0f;
    }

    private void Vacate(Ride ride)
    {
        if (ride.Spot is { } spot) _taken.Remove(spot);
        ride.Spot = null;
    }

    private void Withdraw(Ride ride)
    {
        Vacate(ride);
        ride.Combat = null;
        ride.Told = ride.Scripted = false;
        End(ride);
        ride.Loose = null;
        ride.Car.Remove();
    }
}
