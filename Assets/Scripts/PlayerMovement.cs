using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : NetworkBehaviour
{
    public float moveSpeed = 6f;
    public float turnSpeed = 12f;
    CharacterController cc;

    void Awake() { cc = GetComponent<CharacterController>(); }

    void Update()
    {
        if (!IsOwner) return;              // only move YOUR bunny
        var kb = Keyboard.current;
        if (kb == null) return;

        float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
        float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
        Vector3 dir = new Vector3(x, 0, z).normalized;

        if (dir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);

        cc.SimpleMove(dir * moveSpeed);    // meters per second, gravity included
    }
}