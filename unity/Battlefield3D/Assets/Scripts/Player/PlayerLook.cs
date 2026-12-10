using UnityEngine;

public class PlayerLook : MonoBehaviour
{
    [Header("视角")]
    [SerializeField] float axisScale = 10f;
    [SerializeField] float sensitivity = 0.0022f;
    [SerializeField] float pitchLimit = 1.45f;

    public float Sensitivity => sensitivity;
    public float PitchLimit => pitchLimit;

    public void WriteLook(PlayerCommand cmd, ref BfInput input)
    {
        input.mouseDX = cmd.rawMouseX * axisScale;
        input.mouseDY = -cmd.rawMouseY * axisScale;
    }

    public void Apply(Camera cam, BfFrame frame)
    {
        if (!cam) return;
        float eye = ReadEye();
        cam.transform.position = ToUnity(frame.px, eye + frame.py, frame.pz);
        float cp = Mathf.Cos(frame.pitch);
        Vector3 look = new Vector3(-Mathf.Sin(frame.yaw) * cp, Mathf.Sin(frame.pitch), Mathf.Cos(frame.yaw) * cp);
        if (look.sqrMagnitude > 1e-6f) cam.transform.rotation = Quaternion.LookRotation(look, Vector3.up);
        cam.fieldOfView = frame.fov > 1f ? frame.fov : 74f;
    }

    public static Vector3 ToUnity(float x, float y, float z) => new Vector3(x, y, -z);

    static bool eyeExport = true;

    static float ReadEye()
    {
        if (!eyeExport) return 1.7f;
        try { return BfNative.bf_player_eye(); }
        catch (System.EntryPointNotFoundException)
        {
            eyeExport = false;
            return 1.7f;
        }
    }
}
