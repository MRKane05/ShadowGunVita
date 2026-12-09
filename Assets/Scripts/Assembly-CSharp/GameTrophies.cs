using System;
using System.Collections.Generic;
using UnityEngine;

// Trophies: the 32 in the trophy pack (IDs must match the pack), when they unlock, and the counters
// and run tracking behind them.
//
// Award(id) records the trophy locally (PlayerPrefs) and passes it to the Vita's trophy system. On the
// Vita it's sent through Sony.NP.Trophies.AwardTrophy once the trophy pack is registered; anything
// earned before that (or earned in the editor) is sent again when trophies become available, so
// nothing is lost. The platinum (0) is never awarded by the game: the system gives it when every
// other trophy is unlocked.
//
// In the editor, unlocks are logged as "[Trophy] ..." so the hooks can be tested without a Vita.
// GameTrophies.ResetAllForTesting() clears the local records and counters (not the Vita's own list).
public static class GameTrophies
{
	// ---- trophy IDs (same order as the trophy pack) -------------------------------------------------
	public const int Platinum = 0;
	// 1-9: chapters 1-9 (Welcome Hug ... Last Assembly) = chapter number
	public const int TakingItEasy = 10;
	public const int SeasonedHunter = 11;
	public const int Shadowgun = 12;
	public const int Collector = 13;
	// 14-16: DLC chapters 1-3 (levels 11-13), 17: DLC finished (level 14)
	public const int DlcFinished = 17;
	public const int CardSharp = 18;
	public const int NewLook = 19;
	public const int FullWardrobe = 20;
	public const int BootPrint = 21;
	public const int SizeTwelve = 22;
	public const int ShieldBreaker = 23;
	public const int HeavyMetal = 24;
	public const int ModeSwitch = 25;
	public const int FullArsenal = 26;
	public const int Grounded = 27;
	public const int Untouchable = 28;
	public const int ThroughTheirEyes = 29;
	public const int PureInstinct = 30;
	public const int Flawless = 31;

	public const int Count = 32;

	public const int KickKillsForSizeTwelve = 25;

	public const int CardsForCardSharp = 10;

	public const int CardsForCollector = 20;

	// Weapons with a secondary fire mode, all needed for Full Arsenal
	private static readonly E_WeaponType[] s_SecondaryWeapons =
	{
		E_WeaponType.SMG,
		E_WeaponType.Shotgun,
		E_WeaponType.GrenadeLauncher,
		E_WeaponType.RocketLauncher,
		E_WeaponType.PlasmaRifle
	};

	// ---- saved state --------------------------------------------------------------------------------
	private const string KeyUnlocked = "Trophy_";              // + id: 1 = unlocked
	private const string KeyKickKills = "TrophyCount_KickKills";
	private const string KeySecondaryMask = "TrophyMask_Secondary"; // bit per E_WeaponType
	// The current main-campaign run (started by New Game), for the whole-game trophies
	private const string KeyRunActive = "TrophyRun_Active";
	private const string KeyRunDeaths = "TrophyRun_Deaths";
	private const string KeyRunAllPure = "TrophyRun_AllPure";

	// ---- this level ---------------------------------------------------------------------------------
	private static int s_LevelDeaths;

	private static bool s_LevelAllPure = true;

	// Set by the kick while it deals damage, so kick kills aren't counted as weapon kills
	public static bool KickDamageInProgress;

	private static bool s_SentToVita;

	// Awards go to the Vita one at a time: each waits for the trophy system's reply (awarded,
	// already awarded, failed or error) before the next is sent. Sending them all in one frame (as
	// happened at start-up with many trophies unlocked) can overload the NP toolkit.
	// (fully named: the game has its own Queue<T>, which takes precedence)
	private static readonly System.Collections.Generic.Queue<int> s_VitaQueue = new System.Collections.Generic.Queue<int>();

	private static bool s_AwaitingVitaReply;

	private static float s_VitaReplyTimeout;

	private const float VitaReplyWait = 5f;

	public static bool IsUnlocked(int id)
	{
		return PlayerPrefs.GetInt(KeyUnlocked + id, 0) == 1;
	}

	public static void Award(int id)
	{
		if (id <= Platinum || id >= Count || IsUnlocked(id))
		{
			return;
		}
		PlayerPrefs.SetInt(KeyUnlocked + id, 1);
		PlayerPrefs.Save();
		Debug.Log("[Trophy] unlocked " + id);
		SendToVita(id);
	}

	// ---- events from the game -----------------------------------------------------------------------

	// Game.StartNewGame: a fresh main-campaign run (not the DLC)
	public static void CampaignStarted(int dlc)
	{
		if (dlc != 0)
		{
			return;
		}
		PlayerPrefs.SetInt(KeyRunActive, 1);
		PlayerPrefs.SetInt(KeyRunDeaths, 0);
		PlayerPrefs.SetInt(KeyRunAllPure, 1);
		PlayerPrefs.Save();
	}

	// Mission.Start
	public static void LevelStarted()
	{
		s_LevelDeaths = 0;
		s_LevelAllPure = true;
		CheckCollection(); // catches up anything earned before trophies existed
	}

	// Every frame from the player: is the whole level being played in FPS Pure?
	public static void NoteCameraMode(int cameraMode)
	{
		if (cameraMode != GuiOptions.CameraFirstPerson)
		{
			s_LevelAllPure = false;
		}
	}

	// ComponentPlayer, on the player's death
	public static void PlayerDied()
	{
		s_LevelDeaths++;
		if (InMainCampaign())
		{
			PlayerPrefs.SetInt(KeyRunDeaths, PlayerPrefs.GetInt(KeyRunDeaths, 0) + 1);
			PlayerPrefs.Save();
		}
	}

	// Game.UnlockMission: chapter 1-14 finished (11-14 are the DLC)
	public static void ChapterCompleted(int chapter)
	{
		if (chapter >= 1 && chapter <= 9)
		{
			Award(chapter);
		}
		else if (chapter >= 11 && chapter <= 13)
		{
			Award(chapter + 3); // 14-16
		}
		else if (chapter == 14)
		{
			Award(DlcFinished);
		}
		if (s_LevelDeaths == 0)
		{
			Award(Untouchable);
		}
		if (s_LevelAllPure)
		{
			Award(ThroughTheirEyes);
		}
		if (!InMainCampaign())
		{
			return;
		}
		if (!s_LevelAllPure)
		{
			PlayerPrefs.SetInt(KeyRunAllPure, 0);
			PlayerPrefs.Save();
		}
		if (chapter == 10)
		{
			// The main game finished in the campaign: difficulty trophies (a harder one includes the easier)
			E_GameDifficulty difficulty = Game.Instance.GameDifficulty;
			Award(TakingItEasy);
			if (difficulty >= E_GameDifficulty.Normal)
			{
				Award(SeasonedHunter);
			}
			if (difficulty >= E_GameDifficulty.Hard)
			{
				Award(Shadowgun);
			}
			bool runTracked = PlayerPrefs.GetInt(KeyRunActive, 0) == 1;
			if (runTracked && PlayerPrefs.GetInt(KeyRunAllPure, 0) == 1)
			{
				Award(PureInstinct);
			}
			if (runTracked && difficulty >= E_GameDifficulty.Hard && PlayerPrefs.GetInt(KeyRunDeaths, 0) == 0)
			{
				Award(Flawless);
			}
		}
	}

	// Bonus cards and skins (after a card is picked up, and at each level start)
	public static void CheckCollection()
	{
		int cards = PlayerSkins.CollectedBonusCards();
		if (cards >= CardsForCardSharp)
		{
			Award(CardSharp);
		}
		if (cards >= CardsForCollector)
		{
			Award(Collector);
		}
		// Skins by their card counts (not IsUnlocked, which a debug "unlock all" can force)
		bool any = false;
		bool all = true;
		for (int i = 1; i < PlayerSkins.Skins.Length; i++)
		{
			if (cards >= PlayerSkins.Skins[i].CardsRequired)
			{
				any = true;
			}
			else
			{
				all = false;
			}
		}
		if (any)
		{
			Award(NewLook);
		}
		if (all && PlayerSkins.Skins.Length > 1)
		{
			Award(FullWardrobe);
		}
	}

	// The kick killed an enemy
	public static void KickKill()
	{
		Award(BootPrint);
		int kills = PlayerPrefs.GetInt(KeyKickKills, 0) + 1;
		PlayerPrefs.SetInt(KeyKickKills, kills);
		PlayerPrefs.Save();
		if (kills >= KickKillsForSizeTwelve)
		{
			Award(SizeTwelve);
		}
	}

	// AgentHuman: an enemy died from the player's damage. Credited to the weapon in the player's hands
	// and its current fire mode (explosions don't always say which weapon caused them).
	public static void EnemyKilledByPlayer()
	{
		if (KickDamageInProgress || Player.Instance == null || Player.Instance.Owner == null || Player.Instance.Owner.WeaponComponent == null)
		{
			return;
		}
		WeaponBase weapon = Player.Instance.Owner.WeaponComponent.GetCurrentWeapon();
		if (weapon == null || weapon.FireModeIndex <= 0)
		{
			return;
		}
		int index = Array.IndexOf(s_SecondaryWeapons, weapon.WeaponType);
		if (index < 0)
		{
			return;
		}
		Award(ModeSwitch);
		int mask = PlayerPrefs.GetInt(KeySecondaryMask, 0) | (1 << index);
		PlayerPrefs.SetInt(KeySecondaryMask, mask);
		PlayerPrefs.Save();
		if (mask == (1 << s_SecondaryWeapons.Length) - 1)
		{
			Award(FullArsenal);
		}
	}

	// ---- the Vita's trophy system -------------------------------------------------------------------

	private static bool IsVita
	{
		get
		{
			return Application.platform == RuntimePlatform.PSP2;
		}
	}

	private static void SendToVita(int id)
	{
		if (!IsVita || !s_SentToVita)
		{
			return; // sent with the rest once trophies are available (OnTrophiesAvailable)
		}
		if (!s_VitaQueue.Contains(id))
		{
			s_VitaQueue.Enqueue(id);
		}
	}

	// Called every frame by PSVita_Trophies: sends the next queued award once the last one is answered
	public static void PumpVitaQueue()
	{
		if (!IsVita || !s_SentToVita)
		{
			return;
		}
		if (s_AwaitingVitaReply)
		{
			if (Time.realtimeSinceStartup < s_VitaReplyTimeout)
			{
				return;
			}
			Debug.LogWarning("[Trophy] no reply from the trophy system; carrying on");
			s_AwaitingVitaReply = false;
		}
		if (s_VitaQueue.Count == 0)
		{
			return;
		}
		int id = s_VitaQueue.Dequeue();
		try
		{
			s_AwaitingVitaReply = true;
			s_VitaReplyTimeout = Time.realtimeSinceStartup + VitaReplyWait;
			Sony.NP.Trophies.AwardTrophy(id);
		}
		catch (Exception e)
		{
			s_AwaitingVitaReply = false;
			Debug.LogWarning("[Trophy] couldn't award " + id + ": " + e.Message);
		}
	}

	// The trophy system answered the last award (whatever the answer)
	public static void OnVitaAwardReply()
	{
		s_AwaitingVitaReply = false;
	}

	// Called by PSVita_Trophies once the trophy pack is registered: sends every trophy unlocked so far
	// (ones the Vita already has are simply reported as already awarded)
	public static void OnTrophiesAvailable()
	{
		if (s_SentToVita)
		{
			return;
		}
		s_SentToVita = true;
		for (int id = 1; id < Count; id++)
		{
			if (IsUnlocked(id))
			{
				SendToVita(id);
			}
		}
	}

	private static bool InMainCampaign()
	{
		return Game.Instance != null && Game.Instance.GameType == E_GameType.SinglePlayer && Game.Instance.Dlc == 0;
	}

	public static void ResetAllForTesting()
	{
		for (int id = 0; id < Count; id++)
		{
			PlayerPrefs.DeleteKey(KeyUnlocked + id);
		}
		PlayerPrefs.DeleteKey(KeyKickKills);
		PlayerPrefs.DeleteKey(KeySecondaryMask);
		PlayerPrefs.DeleteKey(KeyRunActive);
		PlayerPrefs.DeleteKey(KeyRunDeaths);
		PlayerPrefs.DeleteKey(KeyRunAllPure);
		PlayerPrefs.Save();
	}
}
