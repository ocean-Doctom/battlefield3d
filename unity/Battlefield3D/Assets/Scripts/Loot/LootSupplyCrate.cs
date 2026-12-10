using UnityEngine;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 敌人阵亡掉落一枚圆形晶核：一半补弹药能量，一半补一格血包。
    /// </summary>
    public class LootSupplyCrate : MonoBehaviour
    {
        public static LootSupplyCrate Spawn(Vector3 position)
        {
            bool med = Random.value < 0.5f;
            EnergyOrb.Spawn(position, med ? EnergyOrb.SupplyKind.Medkit : EnergyOrb.SupplyKind.Ammo, med ? 1f : 100f, null, true);
            return null;
        }
    }
}
