using System;
using System.Collections.Generic;

namespace Battlefield3D.Core
{
    public static class EventBus
    {
        static readonly Dictionary<Type, Delegate> handlers = new Dictionary<Type, Delegate>(16);

        public static void Subscribe<T>(Action<T> handler)
        {
            if (handler == null) return;
            var key = typeof(T);
            handlers.TryGetValue(key, out var existing);
            handlers[key] = (Action<T>)existing + handler;
        }

        public static void Unsubscribe<T>(Action<T> handler)
        {
            if (handler == null || !handlers.TryGetValue(typeof(T), out var existing)) return;
            var next = (Action<T>)existing - handler;
            if (next == null) handlers.Remove(typeof(T));
            else handlers[typeof(T)] = next;
        }

        public static void Publish<T>(T payload)
        {
            if (handlers.TryGetValue(typeof(T), out var existing))
                ((Action<T>)existing)?.Invoke(payload);
        }
    }

    public readonly struct HealthChanged
    {
        public readonly float Current;
        public readonly float Max;
        public HealthChanged(float current, float max) { Current = current; Max = max; }
    }

    public readonly struct EnergyChanged
    {
        public readonly float Current;
        public readonly float Max;
        public EnergyChanged(float current, float max) { Current = current; Max = max; }
    }

    public readonly struct VehicleOccupancyChanged
    {
        public readonly bool Driving;
        public VehicleOccupancyChanged(bool driving) { Driving = driving; }
    }
}
