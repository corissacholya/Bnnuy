using System;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

// Talks to Unity's cloud (Authentication + Relay + Sessions) so players can connect over the internet.
// Add this component to the NetworkManager object. GameUI calls it; it does not draw anything itself.
public class OnlineSession : MonoBehaviour
{
    public const int MaxPlayers = 6;     // the top row of the arena has 6 burrows

    [Tooltip("Tick this when you open two copies of the game on ONE computer, " +
             "so each copy signs in as a different player.")]
    public bool testOnOneComputer = false;

    public string Status { get; private set; } = "";
    public string JoinCode { get; private set; } = "";
    public bool Ready { get; private set; }      // signed in to Unity's cloud
    public bool Busy { get; private set; }       // waiting for the cloud to answer
    public bool InSession => session != null;

    public event Action<string> StatusChanged;   // GameUI listens to this to update its status text

    ISession session;

    void SetStatus(string message)
    {
        Status = message;
        StatusChanged?.Invoke(message);
    }

    // Called when the player opens the Online tab. Safe to call many times.
    public async void Prepare()
    {
        if (Ready || Busy) return;
        Busy = true;
        SetStatus("Connecting to Unity's online services...");
        try
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions();
                if (testOnOneComputer)
                    options.SetProfile("p" + UnityEngine.Random.Range(0, 1000000));
                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            Ready = true;
            SetStatus("Online ready");
        }
        catch (Exception e)
        {
            SetStatus("Could not reach Unity's online services (check internet and the project link)");
            Debug.LogException(e);
        }
        Busy = false;
    }

    // HOST: make a room. The SDK starts the NetworkManager as host (through Relay) by itself.
    public async void CreateRoom()
    {
        if (!Ready || Busy || session != null) return;
        Busy = true;
        SetStatus("Creating room...");
        try
        {
            PlayerGame.ClearSeats();     // all seats free, same as the LAN Host button
            var options = new SessionOptions { MaxPlayers = MaxPlayers }.WithRelayNetwork();
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            JoinCode = session.Code;
            SetStatus("Room created. Code: " + JoinCode);
        }
        catch (Exception e)
        {
            session = null;
            JoinCode = "";
            SetStatus("Could not create the room");
            Debug.LogException(e);
        }
        Busy = false;
    }

    // CLIENT: join a room with its code. The SDK starts the NetworkManager as client by itself.
    public async void JoinRoom(string code)
    {
        if (!Ready || Busy || session != null) return;

        code = (code ?? "").Trim().ToUpper();
        if (code.Length == 0)
        {
            SetStatus("Type the room code first");
            return;
        }

        Busy = true;
        SetStatus("Joining room " + code + "...");
        try
        {
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            SetStatus("Joined the room, connecting...");
        }
        catch (Exception e)
        {
            session = null;
            SetStatus("Could not join the room (check the code)");
            Debug.LogException(e);
        }
        Busy = false;
    }

    // Leave the room (the host closes it). This also stops the NetworkManager.
    // It changes Status quietly, so a message GameUI just showed is not overwritten.
    public async void Leave()
    {
        if (session == null) return;

        var old = session;
        session = null;
        JoinCode = "";
        try
        {
            if (old.IsHost) await old.AsHost().DeleteAsync();
            else await old.LeaveAsync();
        }
        catch (Exception e)
        {
            // Normal when the host already closed the room.
            Debug.LogWarning("Leave: " + e.Message);
        }
        Status = Ready ? "Online ready" : "";
    }
}