using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

// Menus for the bunny game.
// Flow: Title -> Connect (LAN tab or Online tab) -> HUD (in game) -> Leave -> Title
public class GameUI : MonoBehaviour
{
    [Header("Title panel (new)")]
    public GameObject titlePanel;
    public Button playButton;
    public Button quitButton;

    [Header("Connect panel")]
    public GameObject connectPanel;
    public Button lanTabButton;              // new
    public Button onlineTabButton;           // new
    public Button backButton;                // new: Connect panel -> Title
    public TMP_Text statusText;              // "Connecting..." or why something failed

    [Header("LAN group (your old Host / Join controls)")]
    public GameObject lanGroup;              // new empty object that holds the three controls below
    public TMP_InputField ipInput;
    public Button hostButton;
    public Button joinButton;

    [Header("Online group (new)")]
    public GameObject onlineGroup;
    public Button createRoomButton;
    public TMP_InputField roomCodeInput;
    public Button joinRoomButton;
    public OnlineSession online;             // the OnlineSession component on the NetworkManager object

    [Header("HUD")]
    public GameObject hudPanel;
    public TMP_Text timerText;
    public TMP_Text scoreText;
    public TMP_Text resultText;
    public TMP_Text roomCodeText;            // new: shows the room code to the online host
    public Button startButton;
    public Button leaveButton;               // new

    const ushort Port = 7777;
    bool leavingOnPurpose;                   // true after the player pressed Leave

    void Start()
    {
        ShowTitle();
        hudPanel.SetActive(false);
        startButton.gameObject.SetActive(false);   // only Update() shows it, once we are really connected
        SetStatus("");

        playButton.onClick.AddListener(ShowConnect);
        quitButton.onClick.AddListener(OnQuitClicked);
        backButton.onClick.AddListener(ShowTitle);
        lanTabButton.onClick.AddListener(ShowLan);
        onlineTabButton.onClick.AddListener(ShowOnline);

        hostButton.onClick.AddListener(OnHostClicked);
        joinButton.onClick.AddListener(OnJoinClicked);
        createRoomButton.onClick.AddListener(OnCreateRoomClicked);
        joinRoomButton.onClick.AddListener(OnJoinRoomClicked);
        startButton.onClick.AddListener(() => GameManager.Instance.StartRound());
        leaveButton.onClick.AddListener(OnLeaveClicked);

        var nm = NetworkManager.Singleton;

        // Connection approval is set ONCE here, so it runs for LAN hosts AND for online (Relay) hosts.
        // (Before, it was set inside OnHostClicked, which an online host never passes through.)
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = ApproveConnection;

        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;

        if (online != null) online.StatusChanged += SetStatus;
    }

    void OnDestroy()
    {
        if (online != null) online.StatusChanged -= SetStatus;

        var nm = NetworkManager.Singleton;
        if (nm == null) return;
        nm.OnClientConnectedCallback -= OnClientConnected;
        nm.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    // ---------- Screens ----------

    void ShowTitle()
    {
        titlePanel.SetActive(true);
        connectPanel.SetActive(false);
    }

    void ShowConnect()
    {
        titlePanel.SetActive(false);
        connectPanel.SetActive(true);
        ShowLan();
    }

    void ShowLan()
    {
        lanGroup.SetActive(true);
        onlineGroup.SetActive(false);
        SetStatus("");
    }

    void ShowOnline()
    {
        lanGroup.SetActive(false);
        onlineGroup.SetActive(true);

        if (online == null)
        {
            SetStatus("Online mode is not set up (OnlineSession is missing).");
            return;
        }
        SetStatus(online.Status);
        online.Prepare();                    // sign in to Unity's cloud (does nothing if already done)
    }

    void ShowHud() { titlePanel.SetActive(false); connectPanel.SetActive(false); hudPanel.SetActive(true); }

    void ResetHud()
    {
        hudPanel.SetActive(false);
        startButton.gameObject.SetActive(false);
        timerText.text = "";
        scoreText.text = "";
        resultText.text = "";
        if (roomCodeText != null) roomCodeText.text = "";
    }

    void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- Connection approval (host side, for LAN and online) ----------

    void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
                           NetworkManager.ConnectionApprovalResponse response)
    {
        // seat = 0, 1, 2... (lowest free). The client id can be any number, e.g. 9.
        int seat = PlayerGame.ClaimSeat(request.ClientNetworkId);

        response.Approved = true;            // approve everyone: no player limit here (online rooms cap at 6)
        response.CreatePlayerObject = true;
        response.Position = PlayerGame.HomeFor(seat) + Vector3.back * 2f;
        response.Rotation = Quaternion.identity;
    }

    // ---------- LAN ----------

    void OnHostClicked()
    {
        leavingOnPurpose = false;
        var nm = NetworkManager.Singleton;
        // "0.0.0.0" means: accept connections from other computers on the LAN
        nm.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", Port, "0.0.0.0");

        PlayerGame.ClearSeats();             // start with all seats free

        if (!nm.StartHost())
        {
            SetStatus("Could not start the host (is port 7777 already in use?)");
            return;
        }
        ShowHud();
    }

    void OnJoinClicked()
    {
        leavingOnPurpose = false;
        var nm = NetworkManager.Singleton;

        // Keep only digits and dots. This removes spaces and invisible characters that come along
        // when an IP is pasted from a chat app.
        string ip = Regex.Replace(ipInput.text, @"[^0-9.]", "");
        if (ip.Split('.').Length != 4 || !IPAddress.TryParse(ip, out _))
        {
            SetStatus("That is not a full IPv4 address (example: 10.199.151.212)");
            return;
        }

        var utp = nm.GetComponent<UnityTransport>();
        utp.SetConnectionData(ip, Port);
        utp.ConnectTimeoutMS = 1000;         // wait 1 second per try...
        utp.MaxConnectAttempts = 10;         // ...10 tries (about 10 s), then give up

        joinButton.interactable = false;
        SetStatus($"Connecting to {ip} ...");

        if (!nm.StartClient())
        {
            SetStatus("Could not start the client.");
            joinButton.interactable = true;
        }
        // The HUD is shown in OnClientConnected, not here
    }

    // ---------- Online (Relay) ----------

    void OnCreateRoomClicked()
    {
        if (online == null) return;
        leavingOnPurpose = false;
        online.CreateRoom();                 // the HUD is shown in OnClientConnected
    }

    void OnJoinRoomClicked()
    {
        if (online == null) return;
        leavingOnPurpose = false;
        online.JoinRoom(roomCodeInput.text);
    }

    // ---------- Network events ----------

    // Fires on a client when IT is connected, and on the host for every player (and itself).
    // Changed: the host shows the HUD here too, because an online host never presses the LAN Host button.
    void OnClientConnected(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (clientId == nm.LocalClientId) ShowHud();
    }

    // Fires on a client when the join failed or the host went away, and on the host when a player leaves.
    void OnClientDisconnected(ulong clientId)
    {
        var nm = NetworkManager.Singleton;

        if (nm.IsServer)                     // host: a player left, free their seat
        {
            PlayerGame.ReleaseSeat(clientId);
            return;
        }

        if (leavingOnPurpose) return;        // the player pressed Leave: OnLeaveClicked already reset the screen

        bool wasOnline = online != null && online.InSession;
        bool wasPlaying = hudPanel.activeSelf;
        string reason = nm.DisconnectReason; // filled in when the host gives a reason

        if (!string.IsNullOrEmpty(reason))
            SetStatus("Disconnected: " + reason);
        else if (wasPlaying)
            SetStatus("Disconnected: the host left or the connection was lost.");
        else if (wasOnline)
            SetStatus("Could not join the room. Try again, and check that every player has the same build.");
        else
            SetStatus("Could not connect: no answer from the host, or it rejected the connection. " +
                      "Check the IP, the firewall (Private AND Public) and that every laptop has the same build.");

        if (wasOnline) online.Leave();       // forget the room so Join Room works again

        ResetHud();
        titlePanel.SetActive(false);
        connectPanel.SetActive(true);
        joinButton.interactable = true;
        if (nm.IsListening) nm.Shutdown();   // make sure Join can be pressed again
    }

    void OnLeaveClicked()
    {
        leavingOnPurpose = true;
        var nm = NetworkManager.Singleton;

        if (online != null && online.InSession) online.Leave();   // also stops the network
        if (nm.IsListening) nm.Shutdown();

        ResetHud();
        joinButton.interactable = true;
        SetStatus("");
        ShowTitle();
    }

    void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
        else if (!string.IsNullOrEmpty(message)) Debug.Log(message);
    }

    // ---------- Every frame ----------

    void Update()
    {
        // Online buttons only work when signed in to Unity's cloud and not already in a room
        bool canUseOnline = online != null && online.Ready && !online.Busy && !online.InSession;
        createRoomButton.interactable = canUseOnline;
        joinRoomButton.interactable = canUseOnline;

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

        if (roomCodeText != null)
            roomCodeText.text = (online != null && online.InSession && !string.IsNullOrEmpty(online.JoinCode))
                ? "Room code: " + online.JoinCode
                : "";

        var sb = new StringBuilder();
        foreach (var p in PlayerGame.All)
            sb.AppendLine($"{p.DisplayName}: {p.Score.Value}");
        scoreText.text = sb.ToString();
    }
}