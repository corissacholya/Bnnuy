using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum GameState { Lobby, Playing, Finished }

public class GameManager : NetworkBehaviour
{
    public static GameManager Instance { get; private set; }

    public GameObject carrotPrefab;
    public int carrotCount = 12;
    public float roundSeconds = 60f;      // requirement: 60 seconds
    public float spawnHalfWidth = 10f;    // carrots appear at x = -10..10 (arena is -12.5..12.5)
    public float spawnMinZ = -8f, spawnMaxZ = 3.5f;

    public NetworkVariable<GameState> State = new NetworkVariable<GameState>(GameState.Lobby);
    public NetworkVariable<int> SecondsLeft = new NetworkVariable<int>(60);
    public NetworkVariable<FixedString512Bytes> ResultText = new NetworkVariable<FixedString512Bytes>("");

    float timer;

    void Awake() { Instance = this; }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        State.Value = GameState.Lobby;
        SecondsLeft.Value = (int)roundSeconds;
        ResultText.Value = "";
    }

    public void StartRound()               // called by the host's Start button
    {
        if (!IsServer) return;

        foreach (var old in FindObjectsByType<Carrot>(FindObjectsSortMode.None))
            old.NetworkObject.Despawn();
        foreach (var p in PlayerGame.All) p.ResetForNewRound();

        SpawnCarrots(carrotCount);
        timer = roundSeconds;
        SecondsLeft.Value = (int)roundSeconds;
        ResultText.Value = "";
        State.Value = GameState.Playing;
    }

    public void SpawnCarrots(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 pos = new Vector3(
                Random.Range(-spawnHalfWidth, spawnHalfWidth), 0f,
                Random.Range(spawnMinZ, spawnMaxZ));
            var go = Instantiate(carrotPrefab, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            go.GetComponent<NetworkObject>().Spawn();
        }
    }

    void Update()
    {
        if (!IsServer || State.Value != GameState.Playing) return;

        timer -= Time.deltaTime;
        int secs = Mathf.CeilToInt(Mathf.Max(timer, 0f));
        if (secs != SecondsLeft.Value) SecondsLeft.Value = secs;   // sent once per second, not every frame

        if (timer <= 0f) EndRound();
    }

    void EndRound()
    {
        State.Value = GameState.Finished;

        int best = 0;
        foreach (var p in PlayerGame.All) best = Mathf.Max(best, p.Score.Value);

        string names = "";
        int winners = 0;
        foreach (var p in PlayerGame.All)
        {
            if (p.Score.Value != best) continue;
            names += (winners > 0 ? " & " : "") + p.DisplayName;
            winners++;
        }

        ResultText.Value = winners > 1
            ? $"Draw! {names} ({best} carrots)"
            : $"{names} wins with {best} carrots!";
    }
}