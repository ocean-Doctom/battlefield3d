using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerInput))]
public class TownPlayDriver : MonoBehaviour
{
    [Header("移动")]
    [SerializeField] float walkSpeed = 5.2f;
    [SerializeField] float sprintSpeed = 8.2f;
    [SerializeField] float crouchSpeed = 2.6f;
    [SerializeField] float jumpSpeed = 6.5f;
    [SerializeField] float gravity = 16f;

    [Header("胶囊")]
    [SerializeField] float radius = 0.5f;
    [SerializeField] float standHeight = 1.85f;
    [SerializeField] float crouchHeight = 1.2f;
    [SerializeField] float eyeHeight = 1.7f;
    [SerializeField] float crouchEye = 1.1f;
    [SerializeField] float stepOffset = 0.45f;
    [SerializeField] float slopeLimit = 45f;
    [SerializeField] float skinWidth = 0.08f;

    [Header("视角")]
    [SerializeField] float axisScale = 10f;
    [SerializeField] float sensitivity = 0.0022f;
    [SerializeField] float pitchLimit = 1.45f;

    CharacterController body;
    PlayerInput input;
    Camera cam;
    float yaw;
    float pitch;
    float vy;
    bool crouched;

    void Awake()
    {
        if (FindObjectOfType<BattlefieldGame>() != null)
        {
            enabled = false;
            return;
        }
        body = GetComponent<CharacterController>();
        input = GetComponent<PlayerInput>();
        body.radius = radius;
        body.height = standHeight;
        body.center = new Vector3(0f, standHeight * 0.5f, 0f);
        body.stepOffset = stepOffset;
        body.slopeLimit = slopeLimit;
        body.skinWidth = skinWidth;
        body.minMoveDistance = 0f;
        var camGo = new GameObject("TownCamera");
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 800f;
        cam.fieldOfView = 74f;
        camGo.AddComponent<AudioListener>();
        camGo.transform.localPosition = new Vector3(0f, eyeHeight, 0f);
        yaw = transform.eulerAngles.y * Mathf.Deg2Rad;
        transform.rotation = Quaternion.identity;
    }

    public Camera View => cam;

    public void Stop()
    {
        enabled = false;
    }

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (!body || !input) return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;
        }
        bool live = Cursor.lockState == CursorLockMode.Locked;
        var cmd = input.Read(live);
        if (live)
        {
            yaw += cmd.rawMouseX * axisScale * sensitivity;
            pitch += cmd.rawMouseY * axisScale * sensitivity;
            pitch = Mathf.Clamp(pitch, -pitchLimit, pitchLimit);
        }
        bool wantCrouch = (cmd.moveKeys & Bf.KeyCrouch) != 0;
        if (wantCrouch) crouched = true;
        else if (crouched && CanStand()) crouched = false;
        float height = crouched ? crouchHeight : standHeight;
        body.height = height;
        body.center = new Vector3(0f, height * 0.5f, 0f);
        if (cam) cam.transform.localPosition = new Vector3(0f, crouched ? crouchEye : eyeHeight, 0f);
        cam.transform.localRotation = Quaternion.Euler(-pitch * Mathf.Rad2Deg, 0f, 0f);
        transform.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);

        float sin = Mathf.Sin(yaw);
        float cos = Mathf.Cos(yaw);
        Vector3 fwd = new Vector3(sin, 0f, cos);
        Vector3 right = new Vector3(cos, 0f, -sin);
        Vector3 wish = Vector3.zero;
        if ((cmd.moveKeys & Bf.KeyW) != 0) wish += fwd;
        if ((cmd.moveKeys & Bf.KeyS) != 0) wish -= fwd;
        if ((cmd.moveKeys & Bf.KeyD) != 0) wish += right;
        if ((cmd.moveKeys & Bf.KeyA) != 0) wish -= right;
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        bool sprint = (cmd.moveKeys & Bf.KeyShift) != 0 && wish.sqrMagnitude > 0.01f && !crouched;
        float speed = crouched ? crouchSpeed : (sprint ? sprintSpeed : walkSpeed);
        if (body.isGrounded)
        {
            if (vy < 0f) vy = -2f;
            if ((cmd.moveKeys & Bf.KeySpace) != 0 && !crouched) vy = jumpSpeed;
        }
        vy -= gravity * Time.deltaTime;
        var motion = wish * speed;
        motion.y = vy;
        body.Move(motion * Time.deltaTime);
    }

    bool CanStand()
    {
        float r = radius * 0.9f;
        Vector3 p = transform.position;
        Vector3 a = p + Vector3.up * (r + 0.05f);
        Vector3 b = p + Vector3.up * (standHeight - r);
        var hits = Physics.OverlapCapsule(a, b, r, ~0, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            return false;
        }
        return true;
    }
}
