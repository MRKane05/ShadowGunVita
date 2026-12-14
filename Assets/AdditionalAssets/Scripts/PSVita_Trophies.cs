using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Sony NP toolkit set-up for trophies (Vita only). Creates itself when the game starts on a Vita, so it
// doesn't need placing in a scene, and lives for the whole session. Once the trophy pack is registered
// it tells GameTrophies, which then sends every trophy unlocked so far.
public class PSVita_Trophies : MonoBehaviour {
    private static PSVita_Trophies s_Instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateOnVita()
    {
        if (Application.platform != RuntimePlatform.PSP2 || s_Instance != null)
        {
            return;
        }
        new GameObject("PSVita_Trophies").AddComponent<PSVita_Trophies>();
    }

    void Awake()
    {
        // One for the session (a copy placed in a scene, or a second level load, is removed)
        if (s_Instance != null && s_Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        s_Instance = this;
        DontDestroyOnLoad(gameObject);
        if (Application.platform != RuntimePlatform.PSP2)
        {
            enabled = false; // the toolkit's native side only exists on the Vita
            return;
        }
        Sony.NP.Main.Initialize(Sony.NP.Main.kNpToolkitCreate_NoAgeRestriction);
        // Each award's reply lets the next queued award go (see GameTrophies.PumpVitaQueue)
        Sony.NP.Trophies.OnAwardedTrophy += OnAwardReply;
        Sony.NP.Trophies.OnAlreadyAwardedTrophy += OnAwardReply;
        Sony.NP.Trophies.OnAwardTrophyFailed += OnAwardFailed;
        Sony.NP.Trophies.OnTrophyError += OnAwardFailed;
        Sony.NP.Trophies.OnRegisterPackageFailed += OnRegisterFailed;
        if (!Sony.NP.Trophies.TrophiesAreAvailable) {
            //PSVita_OnScreenKeyBoard.ShowMessage("Please wait, registering trophy pack...", Sony.Vita.Dialog.Common.EnumUserMessageType.MSG_DIALOG_BUTTON_TYPE_NONE);

            Sony.NP.Trophies.OnPackageRegistered += OnRegistered;
            Sony.NP.Trophies.RegisterTrophyPack();
        }
    }

    void Update()
    {
        Sony.NP.Main.Update();
        if (Sony.NP.Trophies.TrophiesAreAvailable)
        {
            GameTrophies.OnTrophiesAvailable(); // only does anything the first time
        }
        GameTrophies.PumpVitaQueue();
    }

    void OnAwardReply(Sony.NP.Messages.PluginMessage msg)
    {
        GameTrophies.OnVitaAwardReply();
    }

    void OnAwardFailed(Sony.NP.Messages.PluginMessage msg)
    {
        Debug.LogWarning("[Trophy] award failed");
        GameTrophies.OnVitaAwardReply();
    }

    void OnRegisterFailed(Sony.NP.Messages.PluginMessage msg)
    {
        Debug.LogWarning("[Trophy] trophy pack registration failed - no trophies will be sent this session");
    }

    void OnApplicationQuit()
    {
        if (enabled)
        {
            Sony.NP.Main.ShutDown();
        }
    }

    public void OnRegistered(Sony.NP.Messages.PluginMessage msg)
    {
        //PSVita_OnScreenKeyBoard.CloseMessage(); // (that class isn't in this project; commented like the ShowMessage above)
        GameTrophies.OnTrophiesAvailable();
    }
}
