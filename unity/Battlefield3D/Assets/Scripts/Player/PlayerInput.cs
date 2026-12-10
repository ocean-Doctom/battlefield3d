using UnityEngine;

public struct PlayerCommand
{
    public float rawMouseX;
    public float rawMouseY;
    public int moveKeys;
}

public class PlayerInput : MonoBehaviour
{
    [Header("键位")]
    [SerializeField] KeyCode forward = KeyCode.W;
    [SerializeField] KeyCode back = KeyCode.S;
    [SerializeField] KeyCode left = KeyCode.A;
    [SerializeField] KeyCode right = KeyCode.D;
    [SerializeField] KeyCode sprint = KeyCode.LeftShift;
    [SerializeField] KeyCode jump = KeyCode.Space;
    [SerializeField] KeyCode crouch = KeyCode.LeftControl;

    public PlayerCommand Read(bool live)
    {
        var cmd = new PlayerCommand();
        if (!live) return cmd;
        cmd.rawMouseX = Input.GetAxis("Mouse X");
        cmd.rawMouseY = Input.GetAxis("Mouse Y");
        if (Input.GetKey(forward)) cmd.moveKeys |= Bf.KeyW;
        if (Input.GetKey(left)) cmd.moveKeys |= Bf.KeyA;
        if (Input.GetKey(back)) cmd.moveKeys |= Bf.KeyS;
        if (Input.GetKey(right)) cmd.moveKeys |= Bf.KeyD;
        if (Input.GetKey(sprint)) cmd.moveKeys |= Bf.KeyShift;
        if (Input.GetKey(jump)) cmd.moveKeys |= Bf.KeySpace;
        if (Input.GetKey(crouch)) cmd.moveKeys |= Bf.KeyCrouch;
        return cmd;
    }
}
