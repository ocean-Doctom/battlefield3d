using UnityEngine;

namespace Battlefield3D.Combat
{
    public class WeaponSway : MonoBehaviour
    {
        [Header("鼠标摇摆")]
        [SerializeField] float swayAmount = 0.012f;
        [SerializeField] float maxSway = 0.032f;
        [SerializeField] float swaySmooth = 10f;

        [Header("呼吸微晃")]
        [SerializeField] float breathSpeed = 1.8f;
        [SerializeField] float breathAmount = 0.0035f;

        [Header("弹簧阻尼后坐力默认参数")]
        [SerializeField] float defaultReturnSpeed = 16f;
        [SerializeField] float defaultSnappiness = 22f;
        [SerializeField] float maxKickbackZ = 0.048f;

        Vector3 swayPos;
        Vector3 currentRecoilPos;
        Vector3 recoilVelPos;
        Vector3 currentRecoilEuler;
        Vector3 recoilVelEuler;
        float springStiffness = 240f;
        float springDamping = 15.5f;
        float breathPhase;

        public Vector3 PositionOffset => swayPos + currentRecoilPos;
        public Quaternion RotationOffset => Quaternion.Euler(currentRecoilEuler);

        void Awake()
        {
            springStiffness = 240f;
            springDamping = 15.5f;
        }

        public void Tick(float dt, float mouseX, float mouseY, bool aiming, bool moving)
        {
            float scale = aiming ? 0.22f : 1f;
            float moveMult = moving ? 1.6f : 1f;
            breathPhase += dt * breathSpeed * moveMult;

            float sx = Mathf.Clamp(-mouseX * swayAmount * scale, -maxSway, maxSway);
            float sy = Mathf.Clamp(-mouseY * swayAmount * scale, -maxSway, maxSway);
            Vector3 breath = new Vector3(
                Mathf.Cos(breathPhase * 0.5f) * breathAmount * scale * moveMult,
                Mathf.Sin(breathPhase) * breathAmount * scale * moveMult,
                0f);

            Vector3 targetSway = new Vector3(sx, sy, 0f) + breath;
            float k = 1f - Mathf.Exp(-swaySmooth * dt);
            swayPos = Vector3.Lerp(swayPos, targetSway, k);

            // 欠阻尼弹簧枪身震动：枪口上跳后迅速回弹并带轻微过冲颤抖
            recoilVelPos += (-springStiffness * currentRecoilPos - springDamping * recoilVelPos) * dt;
            currentRecoilPos += recoilVelPos * dt;
            currentRecoilPos.z = Mathf.Clamp(currentRecoilPos.z, -maxKickbackZ, maxKickbackZ * 0.35f);

            recoilVelEuler += (-springStiffness * currentRecoilEuler - springDamping * recoilVelEuler) * dt;
            currentRecoilEuler += recoilVelEuler * dt;
            currentRecoilEuler.x = Mathf.Clamp(currentRecoilEuler.x, -10f, 5f);
            currentRecoilEuler.y = Mathf.Clamp(currentRecoilEuler.y, -4.5f, 4.5f);
            currentRecoilEuler.z = Mathf.Clamp(currentRecoilEuler.z, -4.5f, 4.5f);
        }

        public void AddRecoil(float pitch, float yaw, float kickback, float maxPitch = 6.5f, float returnSpeed = 16f, float snappiness = 22f)
        {
            springStiffness = Mathf.Clamp(snappiness * 11f, 140f, 360f);
            springDamping = Mathf.Clamp(returnSpeed * 0.95f, 10f, 24f);

            float kb = Mathf.Abs(kickback);
            float p = Mathf.Abs(pitch);
            currentRecoilPos.z = Mathf.Clamp(currentRecoilPos.z - kb * 0.45f, -maxKickbackZ, 0.01f);
            recoilVelPos.z -= kb * 16f;
            recoilVelPos.y += kb * 4.5f;

            currentRecoilEuler.x = Mathf.Clamp(currentRecoilEuler.x - p * 0.4f, -Mathf.Abs(maxPitch), 2f);
            recoilVelEuler.x -= p * 18f;
            recoilVelEuler.y += Random.Range(-yaw, yaw) * 16f;
            recoilVelEuler.z += Random.Range(-yaw, yaw) * 14f;
        }

        public void ResetOffsets()
        {
            swayPos = Vector3.zero;
            currentRecoilPos = Vector3.zero;
            recoilVelPos = Vector3.zero;
            currentRecoilEuler = Vector3.zero;
            recoilVelEuler = Vector3.zero;
        }
    }
}
