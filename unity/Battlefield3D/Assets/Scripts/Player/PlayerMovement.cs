using UnityEngine;

public class PlayerMovement : MonoBehaviour
{
    [Header("移动")]
    [SerializeField] float walkSpeed = 5.2f;
    [SerializeField] float sprintSpeed = 8.2f;
    [SerializeField] float crouchSpeed = 2.6f;
    [SerializeField] float jumpSpeed = 6.5f;
    [SerializeField] float gravity = 16f;

    [Header("胶囊")]
    [SerializeField] float radius = 0.5f;
    [SerializeField] float stepOffset = 0.45f;
    [SerializeField] float slopeLimit = 45f;
    [SerializeField] float footSkin = 0.08f;
    [SerializeField] float standHeight = 1.85f;
    [SerializeField] float crouchHeight = 1.2f;
    [SerializeField] float eyeHeight = 1.7f;
    [SerializeField] float crouchEye = 1.1f;
    [SerializeField] float dropDistance = 0.4f;

    static bool tuneExport = true;

    public void Push(PlayerLook look)
    {
        if (!tuneExport) return;
        var tune = new BfLocomotion
        {
            walkSpeed = walkSpeed,
            sprintSpeed = sprintSpeed,
            crouchSpeed = crouchSpeed,
            jumpSpeed = jumpSpeed,
            gravity = gravity,
            radius = radius,
            stepOffset = stepOffset,
            slopeDegrees = slopeLimit,
            standHeight = standHeight,
            crouchHeight = crouchHeight,
            eyeHeight = eyeHeight,
            crouchEye = crouchEye,
            lookSensitivity = look ? look.Sensitivity : 0.0022f,
            pitchLimit = look ? look.PitchLimit : 1.45f,
            dropDistance = dropDistance,
            footSkin = footSkin
        };
        try { BfNative.bf_set_locomotion(ref tune); }
        catch (System.EntryPointNotFoundException) { tuneExport = false; }
    }
}
