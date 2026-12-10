using Battlefield3D.Combat;

namespace Battlefield3D.Match
{
    public interface IDriveable
    {
        bool IsOccupied { get; }
        void Enter(PerspectiveController player);
        void Exit();
        void Drive(float throttle, float steer, bool handbrake, bool boost);
    }
}
