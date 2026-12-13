using UnityEditor;
using UnityEngine;

// Tools > First Person > Animation Rig > <weapon>: an authoring rig for the first-person reload and
// fire-mode clips, built exactly like the game's view model (FirstPersonView.BuildViewModel) with
// that weapon's real model and its first-person settings (offset, tilt, pivot, scale, FOV):
//
//   FP_AnimRig (Camera: the game's first-person FOV and near clip)
//     FirstPersonWeapon   at the weapon's rest pose: Offset and Euler tilt (code moves it in game)
//       AnimBone          <- KEY THIS ONE: position/rotation, starting and ending at rest (zero)
//         Pivot           lines the barrel up with the view; the weapon's pivot/scale overrides
//           (weapon meshes)
//
// The clips (Assets/Resources/FirstPerson, legacy) are made if missing and added to the rig's
// Animation component. Select FirstPersonWeapon, open Window > Animation, choose a clip, then key
// AnimBone. Look through the rig's camera (Game view) to see it as the player will.
public static class FirstPersonAnimRig
{
	private const string Folder = "Assets/Resources/FirstPerson";

	[MenuItem("Tools/First Person/Animation Rig/SMG")]
	private static void RigSMG() { Create(E_WeaponType.SMG, "Weapons/WeaponSMG"); }

	[MenuItem("Tools/First Person/Animation Rig/Shotgun")]
	private static void RigShotgun() { Create(E_WeaponType.Shotgun, "Weapons/WeaponShotgun"); }

	[MenuItem("Tools/First Person/Animation Rig/Grenade Launcher")]
	private static void RigGrenadeLauncher() { Create(E_WeaponType.GrenadeLauncher, "Weapons/WeaponGrenadeLauncher"); }

	[MenuItem("Tools/First Person/Animation Rig/Rocket Launcher")]
	private static void RigRocketLauncher() { Create(E_WeaponType.RocketLauncher, "Weapons/WeaponRocketLauncher"); }

	[MenuItem("Tools/First Person/Animation Rig/Plasma Rifle")]
	private static void RigPlasma() { Create(E_WeaponType.PlasmaRifle, "Weapons/WeaponPlasma"); }

	[MenuItem("Tools/First Person/Animation Rig/Gatling")]
	private static void RigGatling() { Create(E_WeaponType.Gatling, "Weapons/WeaponGatlingPlayer"); }

	private static void Create(E_WeaponType type, string weaponResource)
	{
		GameObject prefab = Resources.Load(weaponResource) as GameObject;
		if (prefab == null)
		{
			Debug.LogError("[FirstPerson] Weapon prefab not found: Resources/" + weaponResource);
			return;
		}
		// The weapon's first-person settings, from FirstPersonView's defaults (a temporary component)
		GameObject temp = new GameObject("FirstPersonViewDefaults");
		temp.hideFlags = HideFlags.HideAndDontSave;
		FirstPersonView defaults = temp.AddComponent<FirstPersonView>();
		FirstPersonView.WeaponSetup setup = null;
		foreach (FirstPersonView.WeaponSetup s in defaults.Weapons)
		{
			if (s.Weapon == type)
			{
				setup = s;
				break;
			}
		}
		if (setup == null)
		{
			setup = new FirstPersonView.WeaponSetup(type, FirstPersonView.ReloadStyle.TiltJolt);
		}
		float fov = defaults.Fov;
		float near = defaults.NearClip;
		Object.DestroyImmediate(temp);

		// The weapon's own clips (FP_Reload_<weapon>) if it has them, otherwise the shared ones
		AnimationClip reload = WeaponClip("FP_Reload", type, 1.5f);
		AnimationClip mode = WeaponClip("FP_FireMode", type, 0.35f);

		GameObject rig = new GameObject("FP_AnimRig (" + type + ")");
		Camera camera = rig.AddComponent<Camera>();
		camera.fieldOfView = fov;
		camera.nearClipPlane = near;
		camera.depth = 10f;

		GameObject root = new GameObject("FirstPersonWeapon");
		root.transform.SetParent(rig.transform, false);
		root.transform.localPosition = setup.Offset;
		root.transform.localRotation = Quaternion.Euler(setup.Euler); // the game's rest pose
		Animation animation = root.AddComponent<Animation>();
		animation.playAutomatically = false;
		animation.AddClip(reload, reload.name);
		animation.AddClip(mode, mode.name);
		animation.clip = reload;

		GameObject bone = new GameObject(FirstPersonView.AnimBoneName);
		bone.transform.SetParent(root.transform, false);

		GameObject pivotObject = new GameObject("Pivot");
		Transform pivot = pivotObject.transform;
		pivot.SetParent(bone.transform, false);

		// The weapon's meshes, copied as the game does (relative to the weapon's root)
		GameObject weaponObject = Object.Instantiate(prefab);
		weaponObject.hideFlags = HideFlags.HideAndDontSave;
		Transform weaponRoot = weaponObject.transform;
		WeaponBase weapon = weaponObject.GetComponent<WeaponBase>();
		Transform muzzle = (weapon != null && weapon.Muzzle != null) ? weapon.Muzzle.transform : null;
		foreach (MeshFilter filter in weaponObject.GetComponentsInChildren<MeshFilter>(true))
		{
			MeshRenderer source = filter.GetComponent<MeshRenderer>();
			if (filter.sharedMesh == null || source == null)
			{
				continue;
			}
			if (muzzle != null && (filter.transform == muzzle || filter.transform.IsChildOf(muzzle)))
			{
				continue; // the muzzle flash (hidden in game until firing)
			}
			GameObject copy = new GameObject(filter.name);
			copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
			copy.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
			Transform t = copy.transform;
			t.SetParent(pivot, false);
			t.localPosition = weaponRoot.InverseTransformPoint(filter.transform.position);
			t.localRotation = Quaternion.Inverse(weaponRoot.rotation) * filter.transform.rotation;
			Vector3 a = filter.transform.lossyScale;
			Vector3 b = weaponRoot.lossyScale;
			t.localScale = new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
		}
		Vector3 barrel = (muzzle != null) ? weaponRoot.InverseTransformPoint(muzzle.position) : Vector3.forward;
		if (barrel.sqrMagnitude < 0.0001f)
		{
			barrel = Vector3.forward;
		}
		Object.DestroyImmediate(weaponObject);
		pivot.localRotation = Quaternion.Inverse(Quaternion.LookRotation(barrel.normalized, Vector3.up));
		if (setup.OverridePivot)
		{
			pivot.localPosition = setup.PivotPosition;
			pivot.localRotation = Quaternion.Euler(setup.PivotEuler);
		}
		pivot.localScale = Vector3.one * setup.Scale;

		Undo.RegisterCreatedObjectUndo(rig, "Create First Person Animation Rig");
		Selection.activeGameObject = root;
		EditorGUIUtility.PingObject(root);
		Debug.Log("[FirstPerson] " + type + " rig created. Select FirstPersonWeapon, open Window > Animation, pick FP_Reload or FP_FireMode, and key AnimBone (not FirstPersonWeapon).");
	}

	private static AnimationClip WeaponClip(string shared, E_WeaponType type, float length)
	{
		AnimationClip own = AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + "/" + shared + "_" + type + ".anim");
		return (own != null) ? own : ClipAsset(shared, length);
	}

	// Tools > First Person > Own Clips > <weapon> > Reload / Fire Mode: gives a weapon its own clip, a
	// copy of the shared one to start from (FP_Reload_<weapon>, used in game instead of the shared clip).
	// Then build that weapon's rig, which picks it up.
	private static void MakeOwnClip(string shared, E_WeaponType type)
	{
		string from = Folder + "/" + shared + ".anim";
		string to = Folder + "/" + shared + "_" + type + ".anim";
		if (AssetDatabase.LoadAssetAtPath<AnimationClip>(to) != null)
		{
			Debug.Log("[FirstPerson] " + to + " already exists");
			Selection.activeObject = AssetDatabase.LoadAssetAtPath<AnimationClip>(to);
			return;
		}
		if (AssetDatabase.LoadAssetAtPath<AnimationClip>(from) == null)
		{
			ClipAsset(shared, (shared == "FP_Reload") ? 1.5f : 0.35f);
		}
		AssetDatabase.CopyAsset(from, to);
		AssetDatabase.ImportAsset(to);
		Selection.activeObject = AssetDatabase.LoadAssetAtPath<AnimationClip>(to);
		Debug.Log("[FirstPerson] Created " + to + " (a copy of " + shared + "). Build the " + type + " rig to key it.");
	}

	[MenuItem("Tools/First Person/Own Clips/SMG/Reload")] private static void OwnReloadSMG() { MakeOwnClip("FP_Reload", E_WeaponType.SMG); }
	[MenuItem("Tools/First Person/Own Clips/SMG/Fire Mode")] private static void OwnModeSMG() { MakeOwnClip("FP_FireMode", E_WeaponType.SMG); }
	[MenuItem("Tools/First Person/Own Clips/Shotgun/Reload")] private static void OwnReloadShotgun() { MakeOwnClip("FP_Reload", E_WeaponType.Shotgun); }
	[MenuItem("Tools/First Person/Own Clips/Shotgun/Fire Mode")] private static void OwnModeShotgun() { MakeOwnClip("FP_FireMode", E_WeaponType.Shotgun); }
	[MenuItem("Tools/First Person/Own Clips/Grenade Launcher/Reload")] private static void OwnReloadGL() { MakeOwnClip("FP_Reload", E_WeaponType.GrenadeLauncher); }
	[MenuItem("Tools/First Person/Own Clips/Grenade Launcher/Fire Mode")] private static void OwnModeGL() { MakeOwnClip("FP_FireMode", E_WeaponType.GrenadeLauncher); }
	[MenuItem("Tools/First Person/Own Clips/Rocket Launcher/Reload")] private static void OwnReloadRL() { MakeOwnClip("FP_Reload", E_WeaponType.RocketLauncher); }
	[MenuItem("Tools/First Person/Own Clips/Rocket Launcher/Fire Mode")] private static void OwnModeRL() { MakeOwnClip("FP_FireMode", E_WeaponType.RocketLauncher); }
	[MenuItem("Tools/First Person/Own Clips/Plasma Rifle/Reload")] private static void OwnReloadPlasma() { MakeOwnClip("FP_Reload", E_WeaponType.PlasmaRifle); }
	[MenuItem("Tools/First Person/Own Clips/Plasma Rifle/Fire Mode")] private static void OwnModePlasma() { MakeOwnClip("FP_FireMode", E_WeaponType.PlasmaRifle); }
	[MenuItem("Tools/First Person/Own Clips/Gatling/Reload")] private static void OwnReloadGatling() { MakeOwnClip("FP_Reload", E_WeaponType.Gatling); }
	[MenuItem("Tools/First Person/Own Clips/Gatling/Fire Mode")] private static void OwnModeGatling() { MakeOwnClip("FP_FireMode", E_WeaponType.Gatling); }

	private static AnimationClip ClipAsset(string name, float length)
	{
		string path = Folder + "/" + name + ".anim";
		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
		if (clip != null)
		{
			if (!clip.legacy)
			{
				Debug.LogWarning("[FirstPerson] " + path + " isn't a legacy clip; the rig's Animation component needs legacy clips.");
			}
			return clip;
		}
		if (!AssetDatabase.IsValidFolder(Folder))
		{
			AssetDatabase.CreateFolder("Assets/Resources", "FirstPerson");
		}
		clip = new AnimationClip();
		clip.name = name;
		clip.legacy = true;
		// Rest keys at the start and end, so the clip has its length and returns to rest
		foreach (string axis in new[] { "x", "y", "z" })
		{
			clip.SetCurve(FirstPersonView.AnimBoneName, typeof(Transform), "localPosition." + axis, AnimationCurve.Linear(0f, 0f, length, 0f));
		}
		clip.SetCurve(FirstPersonView.AnimBoneName, typeof(Transform), "localRotation.x", AnimationCurve.Linear(0f, 0f, length, 0f));
		clip.SetCurve(FirstPersonView.AnimBoneName, typeof(Transform), "localRotation.y", AnimationCurve.Linear(0f, 0f, length, 0f));
		clip.SetCurve(FirstPersonView.AnimBoneName, typeof(Transform), "localRotation.z", AnimationCurve.Linear(0f, 0f, length, 0f));
		clip.SetCurve(FirstPersonView.AnimBoneName, typeof(Transform), "localRotation.w", AnimationCurve.Linear(0f, 1f, length, 1f));
		AssetDatabase.CreateAsset(clip, path);
		AssetDatabase.SaveAssets();
		return clip;
	}
}
