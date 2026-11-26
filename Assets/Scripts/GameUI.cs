using System.Text;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

public class GameUI : MonoBehaviour
{
    [Header("Connect panel")]
    public GameObject connectPanel;
    public TMP_InputField ipInput;
    public Button hostButton;
    public Button joinButton;

    [Header("HUD")]
    public GameObject hudPanel;
    public TMP_Text timerText;
    public TMP_Text scoreText;
    public TMP_Text resultText;
    public Button startButton;

    const ushort Port = 7777;

    void Start()
    {
        hudPanel.SetActive(false);
        hostButton.onClick.AddListener(OnHostClicked);
        joinButton.onClick.AddListener(OnJoinClicked);
        startButton.onClick.AddListener(() => GameManager.Instance.StartRound());
    }

    void OnHostClicked()
    {
        var nm = NetworkManager.Singleton;
        // "0.0.0.0" means: accept connections from other computers on the LAN
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", Port, "0.0.0.0");

        nm.ConnectionApprovalCallback = (request, response) =>
        {
            response.Approved = true;                 // approve everyone: no player limit
            response.CreatePlayerObject = true;
            response.Position = PlayerGame.HomeFor(request.ClientNetworkId) + Vector3.back * 2f;
            response.Rotation = Quaternion.identity;
        };

        nm.StartHost();
        ShowHud();
    }

    void OnJoinClicked()
    {
        var nm = NetworkManager.Singleton;
        nm.GetComponent<UnityTransport>().SetConnectionData(ipInput.text.Trim(), Port);
        nm.StartClient();
        ShowHud();
    }

    void ShowHud() { connectPanel.SetActive(false); hudPanel.SetActive(true); }

    void Update()
    {
        var nm = NetworkManager.Singleton;
        var gm = GameManager.Instance;
        if (nm == null || !nm.IsListening || gm == null || !gm.IsSpawned) return;

        switch (gm.State.Value)
        {
            case GameState.Lobby: timerText.text = "Waiting for host to start..."; break;
            case GameState.Playing: timerText.text = $"Time: {gm.SecondsLeft.Value}"; break;
            case GameState.Finished: timerText.text = "Time's up!"; break;
        }

        resultText.text = gm.ResultText.Value.ToString();
        startButton.gameObject.SetActive(nm.IsServer && gm.State.Value != GameState.Playing);

        var sb = new StringBuilder();
        foreach (var p in PlayerGame.All)
            sb.AppendLine($"{p.DisplayName}: {p.Score.Value}");
        scoreText.text = sb.ToString();
    }
}