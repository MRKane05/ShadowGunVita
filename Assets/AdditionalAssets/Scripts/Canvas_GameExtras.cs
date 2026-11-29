using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class Canvas_GameExtras : MonoBehaviour {
	public static Canvas_GameExtras Instance;

	public CanvasGroup Group_LoadingScreen;
	public Image LoadingScreenBar;
	public TextMeshProUGUI LoadingScreenHint;

	// Use this for initialization
	void Awake () {
		DontDestroyOnLoad(gameObject);
		if (Instance != null)
        {
			Debug.Log("Instance of canvas class already exists");
			DestroyImmediate(gameObject);
        } else
        {
			Instance = this;
        }

	}

	string getHintString()
	{
		string[] splitFile = new string[] { "\r\n", "\r", "\n" };
		char[] splitLine = new char[] { ',' };
		// name
		string full_path = string.Format("{0}/{1}", Application.streamingAssetsPath, "\\LoadingScreenHints.txt");
		StreamReader reader = new StreamReader(full_path);
		string LoadingHintsText = reader.ReadToEnd().Trim();
		reader.Close();

		//TextAsset LoadingHintsFile = Resources.Load("LoadingScreenHints") as TextAsset;
		//Debug.Log("LoadingScreenFileText: " + LoadingHintsText);
		string[] NameLines = LoadingHintsText.Split(splitFile, System.StringSplitOptions.None);
		//Debug.Log("Name Lines Length: " + NameLines.Length);
		return NameLines[(int)Random.Range(0, NameLines.Length)];
	}

	//This grabs a fresh loading screen hint and displays it
	public void TriggerLoadingScreenHint()
    {
		LoadingScreenHint.text = getHintString();
    }

	public void UpdateLoadingBar(float amount, bool bState)
    {
		//Debug.Log(amount);
		//PROBLEM: This loading bar might need tidied - Kano!
		Group_LoadingScreen.alpha = bState? 1.0f : 0.0f;
		Group_LoadingScreen.gameObject.SetActive(bState);
		LoadingScreenBar.fillAmount = amount;
    }
}
