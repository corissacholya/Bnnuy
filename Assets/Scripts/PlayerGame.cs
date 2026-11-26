using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerGame : NetworkBehaviour
{
    public static readonly List<PlayerGame> All = new List<PlayerGame>();

    // Burrow positions lie on an ellipse inside the 25 x 20 arena
    public const float TopRowZ = 7f;      // top row z (the top edge of the arena is z = 10)
    public const float RowSpacing = 4f;   // 4 m between burrows, and between rows
    static readonly float[] SlotX = { -2f, 2f, -6f, 6f, -10f, 10f };


    [Header("Assign in the Inspector")]
    public GameObject carriedCarrot;     // child object shown while carrying
    public GameObject burrowPrefab;      // plain prefab, NOT a network object
    public Renderer[] tintRenderers;     // Body + both ears

    [Header("Tuning")]
    public float pullRange = 2.5f;
    public float depositRange = 2.5f;

    public NetworkVariable<int> Score = new NetworkVariable<int>(0);
    public NetworkVariable<bool> IsCarrying = new NetworkVariable<bool>(false);

    Vector3 home;
    GameObject burrow;

    public string DisplayName => $"Player {OwnerClientId + 1}";

    // Same formula on every computer, so everyone agrees where each burrow is.
    // Turning 137.5 degrees per player spreads burrows out for any number of players.
    public static Vector3 HomeFor(ulong clientId)
    {
        int index = (int)clientId;
        float x = SlotX[index % SlotX.Length];
        float z = TopRowZ - RowSpacing * (index / SlotX.Length);
        return new Vector3(x, 0f, z);
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        home = HomeFor(OwnerClientId);

        Color color = Color.HSVToRGB(((int)OwnerClientId * 0.618f) % 1f, 0.6f, 1f);
        foreach (var r in tintRenderers) r.material.color = color;

        burrow = Instantiate(burrowPrefab, home, Quaternion.identity);
        foreach (var r in burrow.GetComponentsInChildren<Renderer>()) r.material.color = color;

        carriedCarrot.SetActive(IsCarrying.Value);
        IsCarrying.OnValueChanged += OnCarryingChanged;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        IsCarrying.OnValueChanged -= OnCarryingChanged;
        if (burrow != null) Destroy(burrow);
    }

    void OnCarryingChanged(bool oldValue, bool newValue) { carriedCarrot.SetActive(newValue); }

    public void ResetForNewRound()           // host only
    {
        if (!IsServer) return;
        Score.Value = 0;
        IsCarrying.Value = false;
    }

    void Update()
    {
        var gm = GameManager.Instance;
        if (gm == null || gm.State.Value != GameState.Playing) return;

        // HOST decides scoring: carrying + standing in own burrow = +1
        if (IsServer && IsCarrying.Value && FlatDistance(transform.position, home) <= depositRange)
        {
            IsCarrying.Value = false;
            Score.Value++;
        }

        // OWNER asks the host to pull a carrot
        if (IsOwner && !IsCarrying.Value && Keyboard.current != null
            && Keyboard.current.eKey.wasPressedThisFrame)
        {
            Carrot carrot = Carrot.FindNearest(transform.position, pullRange);
            if (carrot != null) PullCarrotRpc(carrot.NetworkObject);
        }
    }

    [Rpc(SendTo.Server)]
    void PullCarrotRpc(NetworkObjectReference carrotRef)
    {
        var gm = GameManager.Instance;
        if (gm.State.Value != GameState.Playing || IsCarrying.Value) return;
        if (!carrotRef.TryGet(out NetworkObject carrotObj)) return;   // already taken by someone else
        if (FlatDistance(transform.position, carrotObj.transform.position) > pullRange + 1f) return;

        carrotObj.Despawn();        // carrot disappears for everyone
        IsCarrying.Value = true;
        gm.SpawnCarrots(1);         // keep the carrot count constant
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }
}