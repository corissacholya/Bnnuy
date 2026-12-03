using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerGame : NetworkBehaviour
{
    public static readonly List<PlayerGame> All = new List<PlayerGame>();

    // Burrows sit side by side along the top of the arena: 6 per row, 4 m apart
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

    // Seat 0 = first player, 1 = second player, ...
    // The HOST decides it and every computer receives it, so name, colour and burrow always agree.
    public NetworkVariable<int> Seat = new NetworkVariable<int>(0);

    Vector3 home;
    GameObject burrow;

    public string DisplayName => $"Player {Seat.Value + 1}";

    // ---------- Seat numbers (used by the host only) ----------
    // OwnerClientId is NOT a seat number. Netcode gives out client ids as connections arrive and
    // never recycles them, so after some retries or rejoins the second player can have id 9.
    // That is why the host keeps its own list: client id -> lowest free seat (0, 1, 2, ...).
    static readonly Dictionary<ulong, int> seatOf = new Dictionary<ulong, int>();

    public static int ClaimSeat(ulong clientId)
    {
        if (seatOf.TryGetValue(clientId, out int seat)) return seat;   // already has one
        seat = 0;
        while (seatOf.ContainsValue(seat)) seat++;                     // lowest seat nobody uses
        seatOf[clientId] = seat;
        return seat;
    }

    public static void ReleaseSeat(ulong clientId) { seatOf.Remove(clientId); }
    public static void ClearSeats() { seatOf.Clear(); }

    // Same formula on every computer, so everyone agrees where each burrow is.
    // Seats 0, 1, 2... fill the top row from the middle outward.
    // After 6 players a new row starts 4 m lower.
    public static Vector3 HomeFor(int seat)
    {
        float x = SlotX[seat % SlotX.Length];
        float z = TopRowZ - RowSpacing * (seat / SlotX.Length);
        return new Vector3(x, 0f, z);
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) Seat.Value = ClaimSeat(OwnerClientId);   // clients get this value together with the spawn

        All.Add(this);
        All.Sort((a, b) => a.Seat.Value.CompareTo(b.Seat.Value));   // same scoreboard order on every computer

        home = HomeFor(Seat.Value);

        Color color = Color.HSVToRGB((Seat.Value * 0.618f) % 1f, 0.6f, 1f);
        foreach (var r in tintRenderers) r.material.color = color;

        burrow = Instantiate(burrowPrefab, home, Quaternion.identity);
        foreach (var r in burrow.GetComponentsInChildren<Renderer>()) r.material.color = color;

        carriedCarrot.SetActive(IsCarrying.Value);
        IsCarrying.OnValueChanged += OnCarryingChanged;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        ReleaseSeat(OwnerClientId);          // free the seat so the next player can take it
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