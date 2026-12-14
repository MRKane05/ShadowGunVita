using System.Collections.Generic;
using UnityEngine;

// Alternative player skins.
//
// Characters built on the player's 24-bone skeleton (rooted at "pelvis", same bone names: the Mutant,
// Elite, Heavy, Shielder, Scientist and Sara) can be drawn on the player instead. The player keeps its
// own bones, animations, weapons, collision and scripts; only the skinned mesh and its material are
// borrowed. Each mesh lists its bones in its own order, so the bone array is rebuilt by name against
// the player's bones. Bones the player doesn't have (such as Sara's jaw) are added to the player's
// skeleton in their rest pose, worked out from the mesh's bind poses.
//
// Rigid-part characters (MongoMan, the level 5 boss robot) are built from separate solid meshes,
// one per bone, so they are drawn by copying those meshes onto the player's matching bones instead
// (see RigidPart and ApplyRigid).
//
// The chosen skin is GuiOptions.playerSkin, applied by ComponentPlayer.Start.
public static class PlayerSkins
{
	public class Skin
	{
		public string Name;

		// Either: a prefab (Resources path) whose skinned mesh and material are borrowed...
		public string PrefabResource;

		// ...or a bare mesh and material (Resources paths) with the mesh's bone names in bind order.
		// Meshes don't store bone names, so these come from the renderer that used the mesh in a scene.
		public string MeshResource;

		public string MaterialResource;

		public string[] BoneNames;

		// Bones to add to the player if missing, as pairs: bone name, parent bone name
		public string[] ExtraBones;

		// Bones to scale while this skin is worn, as pairs: bone name, uniform scale
		public object[] BoneScales;

		public Skin WithBoneScales(params object[] boneScales)
		{
			BoneScales = boneScales;
			return this;
		}

		// ...or rigid parts copied from PrefabResource onto the player's bones (MongoMan)
		public RigidPart[] RigidParts;

		// Size of the rigid parts on the player (the boss is built about 33x player size)
		public float RigidScale = 1f;

		public static Skin FromRigid(string name, string prefabResource, float scale, params RigidPart[] parts)
		{
			Skin skin = new Skin();
			skin.Name = name;
			skin.PrefabResource = prefabResource;
			skin.RigidScale = scale;
			skin.RigidParts = parts;
			return skin;
		}

		// ...or a skinned model (Resources path) made for the player's skeleton outside Unity (MongoMan),
		// re-bound to the player's own bind pose by bone name; see ApplyModel
		public string ModelResource;

		// Optional prefab (Resources path) whose renderers' materials replace the model's imported
		// materials, matched by name (so the model keeps the game's shaders)
		public string MaterialPrefab;

		public static Skin FromModel(string name, string modelResource, string materialPrefab)
		{
			Skin skin = new Skin();
			skin.Name = name;
			skin.ModelResource = modelResource;
			skin.MaterialPrefab = materialPrefab;
			return skin;
		}

		// Class stats: perks and costs while this skin is worn (see SkinStats)
		public SkinStats Stats = new SkinStats();

		// Bonus cards (collectibles) the player must have found to use this skin
		public int CardsRequired;

		public Skin WithCards(int cards)
		{
			CardsRequired = cards;
			return this;
		}

		public Skin WithStats(SkinStats stats)
		{
			Stats = stats;
			return this;
		}

		// true = the player's own model
		public bool IsDefault
		{
			get
			{
				return PrefabResource == null && MeshResource == null && ModelResource == null;
			}
		}

		public static Skin FromPrefab(string name, string prefabResource)
		{
			Skin skin = new Skin();
			skin.Name = name;
			skin.PrefabResource = prefabResource;
			return skin;
		}

		public static Skin FromMesh(string name, string meshResource, string materialResource, string[] boneNames, string[] extraBones)
		{
			Skin skin = new Skin();
			skin.Name = name;
			skin.MeshResource = meshResource;
			skin.MaterialResource = materialResource;
			skin.BoneNames = boneNames;
			skin.ExtraBones = extraBones;
			return skin;
		}
	}

	// Each skin plays as a class: multipliers on the player's stats (1 = unchanged), weapons it
	// always starts a level with, and the lines shown on the skins screen. Applied on every
	// difficulty, on top of the difficulty's own changes.
	//   Health                max health
	//   Speed                 walk, run and cover speed
	//   Roll                  roll distance
	//   DamageTaken           all damage the player takes
	//   ExplosiveDamageTaken  explosions only (on top of DamageTaken)
	//   DamageDealt           damage of the player's shots, grenades, rockets and beams
	//   Reload                reload time (2 = twice as long); the reload animation is sped up or
	//                         slowed to match
	//   Dispersion            spread of shots (higher = less accurate)
	//   AmmoCapacity          spare ammo each weapon can hold
	//   RegenRate             health regained per second
	//   RegenDelay            wait after being hurt before health starts coming back
	public class SkinStats
	{
		public float Health = 1f;

		public float Speed = 1f;

		public float Roll = 1f;

		public float DamageTaken = 1f;

		public float ExplosiveDamageTaken = 1f;

		public float DamageDealt = 1f;

		public float Reload = 1f;

		public float Dispersion = 1f;

		public float AmmoCapacity = 1f;

		public float RegenRate = 1f;

		public float RegenDelay = 1f;

		public E_WeaponType[] StartWeapons = new E_WeaponType[0];

		// Skins screen text: perks, costs and a line of flavour (upper case, like the rest of the menu)
		public string Perks = "";

		public string Costs = "";

		public string Flavour = "";

		public string Description
		{
			get
			{
				// Perks, costs and flavour on lines of their own; the skins screen word-wraps them
				string text = Perks;
				if (Costs.Length > 0)
				{
					text += "\n" + Costs;
				}
				if (Flavour.Length > 0)
				{
					text += "\n\n" + Flavour; // a blank line sets the flavour text apart
				}
				return text;
			}
		}
	}

	// ---- Unlocking ----------------------------------------------------------------------------
	// Skins unlock with bonus cards (the collectibles hidden in the levels: 16 in the main game,
	// 4 in the DLC). Each skin's CardsRequired is set with WithCards in the Skins list.

	public const int TotalBonusCards = 20;

	// Set by the main menu's "unlock all" debug switch, which also unlocks levels and extras
	public static bool UnlockAll;

	public static int CollectedBonusCards()
	{
		int count = 0;
		for (int id = 1; id <= TotalBonusCards; id++)
		{
			if (InteractionObjectCollectible.CollectibleFound(id))
			{
				count++;
			}
		}
		return count;
	}

	public static bool IsUnlocked(int index)
	{
		index = ClampIndex(index);
		return index == 0 || UnlockAll || CollectedBonusCards() >= Skins[index].CardsRequired;
	}

	// The worn skin's stats (the saved choice; F8 / Select also update it)
	public static SkinStats ActiveStats
	{
		get
		{
			return Skins[ClampIndex(GuiOptions.playerSkin)].Stats;
		}
	}

	// One solid part of a rigid-part skin, attached to one of the player's bones.
	//
	// The boss and the player have different rest poses and their bones point along different
	// local axes, so each part is turned to fit: the part's direction in the boss (PartFrom ->
	// PartTo, in the boss prefab's pose) is lined up with the bone's direction in the player
	// (BoneFrom -> BoneTo, in the player's bind pose), using the character's facing to set the
	// twist. A "#" as PartTo means the centre of the part's own mesh (for parts with no child).
	//
	// The part is copied with its children, except other parts, the Extra objects (copied under
	// this part instead, keeping their place relative to it) and the boss-only objects in
	// s_RigidSkip. Tuning, if a part looks off in game:
	//   ScaleMul    - size relative to the skin's RigidScale
	//   AxisOffset  - metres to slide the part along the bone direction (+ toward BoneTo)
	//   Tweak       - extra rotation in degrees, in the part's own axes
	public class RigidPart
	{
		public string Part;

		public string Bone;

		public string PartFrom;

		public string PartTo;

		public string BoneFrom;

		public string BoneTo;

		public string[] Extra;

		public float ScaleMul = 1f;

		public float AxisOffset;

		public Vector3 Tweak;

		public RigidPart(string part, string bone, string partFrom, string partTo, string boneFrom, string boneTo, params string[] extra)
		{
			Part = part;
			Bone = bone;
			PartFrom = partFrom;
			PartTo = partTo;
			BoneFrom = boneFrom;
			BoneTo = boneTo;
			Extra = extra;
		}
	}

	// MongoMan as rigid parts on the player's bones. No longer in the skins list (the joints
	// separated as the torso moved), but kept as the source for the Blender parts kit exporter.
	public static readonly Skin MongoManRigid = Skin.FromRigid("MongoMan", "enemies/Enemy_MinibossL05", 0.03f,
			new RigidPart("pelvis", "pelvis", "pelvis", "body", "pelvis", "stomach") { ScaleMul = 1.25f }, // carries the belly plate
			new RigidPart("body", "stomach", "body", "head", "stomach", "neck", "Hearth", "heartglow") { ScaleMul = 1.25f },
			new RigidPart("head", "head", "body", "head", "neck", "head") { ScaleMul = 1.2f }, // carries chin, eyes, mouth glow
			new RigidPart("Larm", "Larm", "Larm", "Lforearm", "Larm", "Lforearm"),
			new RigidPart("Lforearm", "Lforearm", "Lforearm", "Lhand", "Lforearm", "Lwrist"),
			new RigidPart("Lhand", "Lwrist", "Lhand", "Lfingers", "Lwrist", "Lfingers"),
			new RigidPart("Lfingers", "Lfingers", "Lhand", "Lfingers", "Lwrist", "Lfingers", "Lfinger"),
			new RigidPart("Lthumb", "Lthumb", "Lhand", "Lthumb", "Lwrist", "Lthumb"),
			new RigidPart("Rarm", "Rarm", "Rarm", "Rforearm", "Rarm", "Rforearm"),
			new RigidPart("Rforearm", "Rforearm", "Rforearm", "Rhand", "Rforearm", "Rwrist"),
			new RigidPart("Rhand", "Rwrist", "Rhand", "Rfingers", "Rwrist", "Rfingers"),
			new RigidPart("Rfingers", "Rfingers", "Rhand", "Rfingers", "Rwrist", "Rfingers", "Rfinger"),
			new RigidPart("Rthumb", "Rthumb", "Rhand", "Rthumb", "Rwrist", "Rthumb"),
			new RigidPart("Lthigh", "Lthigh", "Lthigh", "Lcalf", "Lthigh", "Lcalf") { ScaleMul = 0.95f },
			new RigidPart("Lcalf", "Lcalf", "Lcalf", "#", "Lcalf", "Lfoot") { ScaleMul = 0.95f },
			new RigidPart("Rthigh", "Rthigh", "Rthigh", "Rcalf", "Rthigh", "Rcalf") { ScaleMul = 0.95f },
			new RigidPart("Rcalf", "Rcalf", "Rcalf", "#", "Rcalf", "Rfoot") { ScaleMul = 0.95f });

	// Boss weapons, hit zones and effects, left out of the MongoMan skin (prefix match)
	private static readonly string[] s_RigidSkip = new string[] { "gun", "rocket", "grenade", "howling", "muzzle", "p_RocketSteam", "boss_dech" };

	private const string RigidPartPrefix = "Skin_";

	public static readonly Skin[] Skins = new Skin[]
	{
		Skin.FromPrefab("Default", null).WithCards(0).WithStats(new SkinStats
		{
			Perks = "BALANCED ALL-ROUNDER",
			Flavour = "JOHN SLADE. A TRUE SHADOWGUN: NO TRICKS, NO WEAKNESSES, ALL PROFESSIONAL."
		}),
		Skin.FromPrefab("Mutant", "enemies/EnemyMutant").WithCards(2).WithStats(new SkinStats
		{
			Health = 1.25f, RegenRate = 1.3f, Speed = 0.9f,
			Perks = "+25% HEALTH, FASTER HEALING", Costs = "-10% SPEED",
			Flavour = "MUTATED IN THE DOCTOR'S TANKS TO SOAK UP PUNISHMENT AND LAY DOWN LEAD."
		}),
		Skin.FromPrefab("Shielder", "enemies/EnemyShielder").WithCards(4).WithStats(new SkinStats
		{
			DamageTaken = 0.75f, Speed = 1.1f, Health = 0.75f,
			Perks = "TAKES 25% LESS DAMAGE, +10% SPEED", Costs = "-25% HEALTH",
			Flavour = "LIGHT ON ARMOUR, QUICK ON HIS FEET, HE LETS THE SHIELD DO THE WORK."
		}),
		Skin.FromPrefab("Elite", "enemies/EnemyElite").WithCards(6).WithStats(new SkinStats
		{
			DamageDealt = 1.15f, Health = 0.85f,
			StartWeapons = new E_WeaponType[1] { E_WeaponType.GrenadeLauncher },
			Perks = "+15% DAMAGE, STARTS WITH GRENADE LAUNCHER", Costs = "-15% HEALTH",
			Flavour = "THE DOCTOR'S BEST SOLDIERS. THEY HIT HARD, AND NEVER HOLD BACK."
		}),
		Skin.FromPrefab("Heavy", "enemies/EnemyHeavy").WithCards(9).WithStats(new SkinStats
		{
			Health = 1.4f, AmmoCapacity = 1.5f, Speed = 0.8f, Reload = 1.6f,
			StartWeapons = new E_WeaponType[1] { E_WeaponType.Gatling },
			Perks = "+40% HEALTH, +50% AMMO, STARTS WITH GATLING", Costs = "-20% SPEED, MUCH SLOWER RELOAD",
			Flavour = "A WALKING ARSENAL. SLOW TO MOVE, AND SLOWER TO STOP."
		}),
		// "EnemyScientist" in the game files, but the model is a Toltech R.A.T.S. mercenary
		Skin.FromPrefab("R.A.T.S.", "enemies/EnemyScientist").WithCards(12).WithStats(new SkinStats
		{
			Reload = 0.65f, RegenDelay = 0.6f, Health = 0.8f, DamageDealt = 0.9f, Dispersion = 1.25f,
			StartWeapons = new E_WeaponType[1] { E_WeaponType.PlasmaRifle },
			Perks = "35% FASTER RELOAD, HEALS SOONER, STARTS WITH PLASMA RIFLE", Costs = "-20% HEALTH, -10% DAMAGE, LESS ACCURATE",
			Flavour = "TOLTECH HIRED GUN. QUICK TO RELOAD, QUICKER TO SPRAY AND PRAY."
		}),
		// Sara only exists in level_14_dlc's scene, so her mesh and material live in Resources/skins.
		// Bone order taken from her SkinnedMeshRenderer in level_14_dlc; face_jaw is extra.
		Skin.FromMesh("Sara", "skins/sara", "skins/sara_MAT", new string[25]
		{
			"pelvis", "chest", "Larm", "Lshoulder", "neck", "head", "Ribs", "stomach", "Lthigh", "Rarm",
			"Rshoulder", "Rthigh", "Lcalf", "Lfoot", "Lforearm", "Lthumb", "Lwrist", "Lfingers", "Rcalf", "Rfoot",
			"Rforearm", "Rthumb", "Rwrist", "Rfingers", "face_jaw"
		}, new string[2] { "face_jaw", "head" }).WithBoneScales("head", 1.1f) // bigger head evens out her head/shoulder ratio
		.WithCards(15).WithStats(new SkinStats
		{
			Speed = 1.07f, Roll = 1.25f, RegenRate = 0.75f,
			Perks = "+7% SPEED, LONGER ROLL", Costs = "SLOWER HEALING",
			Flavour = "BUILT FOR LOOKS, BRAINS, AND AGILITY, NOT FOR COMBAT."
		}),
		// Dr Simon's mechanical body (the level 5 boss; "MongoMan" / Enemy_MinibossL05 in the game's
		// files), skinned in Blender to the player's skeleton from the parts kit (Tools > Skins >
		// Export MongoMan for Blender). Uses the boss's own materials. The card shows "DR SIMON".
		Skin.FromModel("Dr Simon", "skins/MongoMan", "enemies/Enemy_MinibossL05").WithCards(18).WithStats(new SkinStats
		{
			Health = 1.3f, Speed = 1.1f, DamageTaken = 0.8f, ExplosiveDamageTaken = 0.5f, Reload = 1.35f, Dispersion = 1.3f,
			Perks = "+30% HEALTH, +10% SPEED, -20% DAMAGE TAKEN, HALF FROM EXPLOSIONS", Costs = "SLOWER RELOAD, LESS ACCURATE",
			Flavour = "DR EDGAR SIMON'S MECHANICAL BODY. A GENIUS, NOT A MARKSMAN."
		})
	};

	// The player's own model, captured before the first swap so it can be put back
	public class OriginalModel
	{
		public Mesh Mesh;

		public Material[] Materials;

		public Transform[] Bones;

		public Transform RootBone;

		public Bounds LocalBounds;

		public Material DiffuseMaterial;

		// Bones scaled by the current skin, with their scale before it, so they can be put back
		public Dictionary<Transform, Vector3> ScaledBones = new Dictionary<Transform, Vector3>();
	}

	private static void RestoreBoneScales(OriginalModel original)
	{
		foreach (KeyValuePair<Transform, Vector3> scaled in original.ScaledBones)
		{
			if (scaled.Key != null)
			{
				scaled.Key.localScale = scaled.Value;
			}
		}
		original.ScaledBones.Clear();
	}

	private static void ApplyBoneScales(Skin skin, OriginalModel original, Dictionary<string, Transform> playerBones)
	{
		if (skin.BoneScales == null)
		{
			return;
		}
		for (int i = 0; i + 1 < skin.BoneScales.Length; i += 2)
		{
			Transform bone;
			if (!playerBones.TryGetValue((string)skin.BoneScales[i], out bone))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": no bone " + skin.BoneScales[i] + " to scale");
				continue;
			}
			if (!original.ScaledBones.ContainsKey(bone))
			{
				original.ScaledBones.Add(bone, bone.localScale);
			}
			bone.localScale = original.ScaledBones[bone] * (float)skin.BoneScales[i + 1];
		}
	}

	public static int ClampIndex(int index)
	{
		if (index < 0 || index >= Skins.Length)
		{
			return 0;
		}
		return index;
	}

	// Draws the player with skin 'index'. 'original' should start as null and be kept by the caller;
	// it records the player's own model the first time so the default skin can be restored.
	// Returns false (and leaves the current model) if the skin can't be applied.
	public static bool Apply(AgentHuman player, ref OriginalModel original, int index)
	{
		if (player == null)
		{
			return false;
		}
		SkinnedMeshRenderer renderer = player.GetComponentInChildren(typeof(SkinnedMeshRenderer)) as SkinnedMeshRenderer;
		if (renderer == null)
		{
			Debug.LogWarning("[PlayerSkin] Player has no SkinnedMeshRenderer");
			return false;
		}
		if (original == null)
		{
			original = new OriginalModel();
			original.Mesh = renderer.sharedMesh;
			original.Materials = renderer.sharedMaterials;
			original.Bones = renderer.bones;
			original.RootBone = renderer.rootBone;
			original.LocalBounds = renderer.localBounds;
			original.DiffuseMaterial = player.DiffuseMaterial;
		}

		Skin skin = Skins[ClampIndex(index)];
		RemoveRigidParts(player);
		if (skin.RigidParts != null)
		{
			RestoreBoneScales(original);
			return ApplyRigid(player, renderer, original, skin);
		}
		if (skin.ModelResource != null)
		{
			RestoreBoneScales(original);
			return ApplyModel(player, renderer, original, skin);
		}
		if (skin.IsDefault)
		{
			RestoreBoneScales(original);
			renderer.sharedMesh = original.Mesh;
			renderer.bones = original.Bones;
			renderer.rootBone = original.RootBone;
			renderer.localBounds = original.LocalBounds;
			renderer.sharedMaterials = original.Materials;
			player.DiffuseMaterial = original.DiffuseMaterial;
			return true;
		}

		Mesh mesh;
		Material material;
		string[] boneNames;
		string rootBoneName;
		Bounds localBounds;
		if (!LoadSkin(skin, out mesh, out material, out boneNames, out rootBoneName, out localBounds))
		{
			return false;
		}
		Matrix4x4[] bindPoses = mesh.bindposes;
		if (bindPoses.Length != boneNames.Length)
		{
			Debug.LogWarning("[PlayerSkin] " + skin.Name + ": mesh has " + bindPoses.Length + " bind poses but " + boneNames.Length + " bone names");
			return false;
		}

		// The player's bones by name (first match wins; bones come before weapon parts in the hierarchy)
		Dictionary<string, Transform> playerBones = new Dictionary<string, Transform>();
		Component[] transforms = player.GetComponentsInChildren(typeof(Transform), true);
		for (int i = 0; i < transforms.Length; i++)
		{
			if (!playerBones.ContainsKey(transforms[i].name))
			{
				playerBones.Add(transforms[i].name, transforms[i] as Transform);
			}
		}

		// Add any extra bones the skin needs (left in place afterwards; unused bones cost nothing)
		if (skin.ExtraBones != null)
		{
			for (int i = 0; i + 1 < skin.ExtraBones.Length; i += 2)
			{
				if (!AddExtraBone(skin, skin.ExtraBones[i], skin.ExtraBones[i + 1], boneNames, bindPoses, playerBones))
				{
					return false;
				}
			}
		}

		// The mesh's bones, in its own order, mapped onto the player's skeleton
		Transform[] bones = new Transform[boneNames.Length];
		for (int i = 0; i < boneNames.Length; i++)
		{
			if (!playerBones.TryGetValue(boneNames[i], out bones[i]))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": player has no bone named " + boneNames[i]);
				return false;
			}
		}
		Transform rootBone;
		if (rootBoneName == null || !playerBones.TryGetValue(rootBoneName, out rootBone))
		{
			rootBone = original.RootBone;
		}

		RestoreBoneScales(original);
		ApplyBoneScales(skin, original, playerBones);

		renderer.sharedMesh = mesh;
		renderer.bones = bones;
		renderer.rootBone = rootBone;
		renderer.localBounds = localBounds;
		renderer.sharedMaterials = new Material[1] { material };
		// The player's spawn fade-in and ResetMaterial switch back to DiffuseMaterial
		player.DiffuseMaterial = material;
		return true;
	}

	private static bool LoadSkin(Skin skin, out Mesh mesh, out Material material, out string[] boneNames, out string rootBoneName, out Bounds localBounds)
	{
		mesh = null;
		material = null;
		boneNames = null;
		rootBoneName = null;
		localBounds = new Bounds(Vector3.zero, Vector3.one);

		if (skin.PrefabResource != null)
		{
			GameObject prefab = Resources.Load(skin.PrefabResource, typeof(GameObject)) as GameObject;
			if (prefab == null)
			{
				Debug.LogWarning("[PlayerSkin] Can't load " + skin.PrefabResource);
				return false;
			}
			SkinnedMeshRenderer source = prefab.GetComponentInChildren(typeof(SkinnedMeshRenderer), true) as SkinnedMeshRenderer;
			if (source == null || source.sharedMesh == null)
			{
				Debug.LogWarning("[PlayerSkin] " + skin.PrefabResource + " has no skinned mesh");
				return false;
			}
			Transform[] sourceBones = source.bones;
			boneNames = new string[sourceBones.Length];
			for (int i = 0; i < sourceBones.Length; i++)
			{
				if (sourceBones[i] == null)
				{
					Debug.LogWarning("[PlayerSkin] " + skin.PrefabResource + " has a missing bone");
					return false;
				}
				boneNames[i] = sourceBones[i].name;
			}
			mesh = source.sharedMesh;
			rootBoneName = (source.rootBone != null) ? source.rootBone.name : null;
			localBounds = source.localBounds;

			// Enemies spawn with a different renderer material (the Mutant's is a glowing-eyes spawn
			// variant) and switch to their DiffuseMaterial afterwards, so use that as the normal look.
			AgentHuman sourceAgent = prefab.GetComponent<AgentHuman>();
			material = (sourceAgent != null && sourceAgent.DiffuseMaterial != null) ? sourceAgent.DiffuseMaterial : source.sharedMaterial;
			return true;
		}

		mesh = Resources.Load(skin.MeshResource, typeof(Mesh)) as Mesh;
		material = Resources.Load(skin.MaterialResource, typeof(Material)) as Material;
		if (mesh == null || material == null)
		{
			Debug.LogWarning("[PlayerSkin] Can't load " + skin.MeshResource + " / " + skin.MaterialResource);
			return false;
		}
		boneNames = skin.BoneNames;
		rootBoneName = "pelvis";
		// Generous box around the pelvis so the character is never culled while on screen
		localBounds = new Bounds(Vector3.zero, new Vector3(2.5f, 2.5f, 2.5f));
		return true;
	}

	// ---- Skinned models made outside Unity ------------------------------------------------------
	//
	// The model only has to use the player's bone names and be bound in the player's rest pose.
	// Its own bind poses (bone roll, axis conversion, unit scale, any overall rotation from the
	// export) are not trusted: its rest pose is lined up with the player's from a few bone
	// positions (pelvis, head, thighs), and the mesh is given the player's own bind poses, so it
	// skins exactly like the player's mesh.

	private static Dictionary<string, Mesh> s_ModelMeshes = new Dictionary<string, Mesh>();

	private static Dictionary<string, Material[]> s_ModelMaterials = new Dictionary<string, Material[]>();

	private static Dictionary<string, string[]> s_ModelBoneNames = new Dictionary<string, string[]>();

	private static bool ApplyModel(AgentHuman player, SkinnedMeshRenderer renderer, OriginalModel original, Skin skin)
	{
		Mesh mesh;
		Material[] materials;
		string[] boneNames;
		if (!s_ModelMeshes.TryGetValue(skin.Name, out mesh) || mesh == null)
		{
			if (!BuildModelMesh(skin, original, out mesh, out materials, out boneNames))
			{
				return false;
			}
			s_ModelMeshes[skin.Name] = mesh;
			s_ModelMaterials[skin.Name] = materials;
			s_ModelBoneNames[skin.Name] = boneNames;
		}
		materials = s_ModelMaterials[skin.Name];
		boneNames = s_ModelBoneNames[skin.Name];

		Dictionary<string, Transform> playerBones = new Dictionary<string, Transform>();
		foreach (Transform bone in original.Bones)
		{
			if (bone != null && !playerBones.ContainsKey(bone.name))
			{
				playerBones.Add(bone.name, bone);
			}
		}
		Transform[] bones = new Transform[boneNames.Length];
		for (int i = 0; i < boneNames.Length; i++)
		{
			playerBones.TryGetValue(boneNames[i], out bones[i]);
		}

		renderer.sharedMesh = mesh;
		renderer.bones = bones;
		renderer.rootBone = original.RootBone;
		renderer.localBounds = new Bounds(Vector3.zero, new Vector3(2.5f, 2.5f, 2.5f));
		renderer.sharedMaterials = materials;
		player.DiffuseMaterial = materials[0];
		return true;
	}

	private static bool BuildModelMesh(Skin skin, OriginalModel original, out Mesh mesh, out Material[] materials, out string[] boneNames)
	{
		mesh = null;
		materials = null;
		boneNames = null;
		GameObject model = Resources.Load(skin.ModelResource, typeof(GameObject)) as GameObject;
		SkinnedMeshRenderer source = (model != null) ? model.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
		if (source == null || source.sharedMesh == null)
		{
			Debug.LogWarning("[PlayerSkin] " + skin.Name + ": can't load a skinned mesh from Resources/" + skin.ModelResource);
			return false;
		}

		// The player's bones and bind poses by name
		Matrix4x4[] playerBind = original.Mesh.bindposes;
		Dictionary<string, int> playerIndex = new Dictionary<string, int>();
		for (int i = 0; i < original.Bones.Length && i < playerBind.Length; i++)
		{
			if (original.Bones[i] != null && !playerIndex.ContainsKey(original.Bones[i].name))
			{
				playerIndex.Add(original.Bones[i].name, i);
			}
		}

		// The model's bones, which must all exist in the player
		Transform[] sourceBones = source.bones;
		Matrix4x4[] sourceBind = source.sharedMesh.bindposes;
		boneNames = new string[sourceBones.Length];
		Dictionary<string, int> sourceIndex = new Dictionary<string, int>();
		for (int i = 0; i < sourceBones.Length; i++)
		{
			if (sourceBones[i] == null || !playerIndex.ContainsKey(sourceBones[i].name))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": bone " + ((sourceBones[i] != null) ? sourceBones[i].name : "(missing)") + " isn't one of the player's bones");
				return false;
			}
			boneNames[i] = sourceBones[i].name;
			sourceIndex[boneNames[i]] = i;
		}

		// Line up the model's rest pose with the player's
		Matrix4x4 modelToPlayer;
		if (!FitRestPose(skin, sourceIndex, sourceBind, playerIndex, playerBind, out modelToPlayer))
		{
			return false;
		}

		// A copy of the mesh carrying the player's bind poses (in the model's bone order), moved
		// into the player's mesh space by modelToPlayer
		mesh = Object.Instantiate(source.sharedMesh);
		mesh.name = source.sharedMesh.name + "_PlayerBind";
		Matrix4x4[] bind = new Matrix4x4[boneNames.Length];
		for (int i = 0; i < boneNames.Length; i++)
		{
			bind[i] = playerBind[playerIndex[boneNames[i]]] * modelToPlayer;
		}
		mesh.bindposes = bind;

		materials = ModelMaterials(skin, source.sharedMaterials);
		return true;
	}

	// The transform (rotation, uniform scale, offset) taking the model's rest pose onto the
	// player's: from the pelvis, the head and the thighs. Logs how far the other joints end up
	// from the player's, as a check of the model's rest pose.
	private static bool FitRestPose(Skin skin, Dictionary<string, int> sourceIndex, Matrix4x4[] sourceBind, Dictionary<string, int> playerIndex, Matrix4x4[] playerBind, out Matrix4x4 modelToPlayer)
	{
		modelToPlayer = Matrix4x4.identity;
		string[] keys = new string[4] { "pelvis", "head", "Lthigh", "Rthigh" };
		Vector3[] a = new Vector3[4];
		Vector3[] b = new Vector3[4];
		for (int i = 0; i < keys.Length; i++)
		{
			if (!sourceIndex.ContainsKey(keys[i]) || !playerIndex.ContainsKey(keys[i]))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": the model needs a " + keys[i] + " bone to line it up");
				return false;
			}
			a[i] = sourceBind[sourceIndex[keys[i]]].inverse.GetColumn(3);
			b[i] = playerBind[playerIndex[keys[i]]].inverse.GetColumn(3);
		}
		Vector3 upA = a[1] - a[0];
		Vector3 upB = b[1] - b[0];
		Vector3 sideA = a[3] - a[2];
		Vector3 sideB = b[3] - b[2];
		if (upA.sqrMagnitude < 1e-8f || sideA.sqrMagnitude < 1e-8f)
		{
			Debug.LogWarning("[PlayerSkin] " + skin.Name + ": the model's pelvis, head and thighs are on top of each other");
			return false;
		}
		Quaternion frameA = Quaternion.LookRotation(Vector3.Cross(sideA, upA).normalized, upA.normalized);
		Quaternion frameB = Quaternion.LookRotation(Vector3.Cross(sideB, upB).normalized, upB.normalized);
		Quaternion rotation = frameB * Quaternion.Inverse(frameA);
		float scale = upB.magnitude / upA.magnitude;
		Vector3 offset = b[0] - rotation * (a[0] * scale);
		modelToPlayer = Matrix4x4.TRS(offset, rotation, Vector3.one * scale);

		float worst = 0f;
		string worstBone = "";
		foreach (KeyValuePair<string, int> bone in sourceIndex)
		{
			Vector3 p = modelToPlayer.MultiplyPoint3x4(sourceBind[bone.Value].inverse.GetColumn(3));
			Vector3 q = playerBind[playerIndex[bone.Key]].inverse.GetColumn(3);
			float d = Vector3.Distance(p, q);
			if (d > worst)
			{
				worst = d;
				worstBone = bone.Key;
			}
		}
		if (worst > 0.03f)
		{
			Debug.LogWarning("[PlayerSkin] " + skin.Name + ": the model's rest pose differs from the player's by up to " + worst.ToString("0.000") + " m (" + worstBone + "); parts near that bone may sit off");
		}
		return true;
	}

	// The model's materials, swapped for the material prefab's materials of the same name where
	// there is one (Unity names imported materials after the Blender ones, which came from the OBJ)
	private static Material[] ModelMaterials(Skin skin, Material[] imported)
	{
		Material[] result = (Material[])imported.Clone();
		if (skin.MaterialPrefab == null)
		{
			return result;
		}
		GameObject prefab = Resources.Load(skin.MaterialPrefab, typeof(GameObject)) as GameObject;
		if (prefab == null)
		{
			return result;
		}
		Dictionary<string, Material> byName = new Dictionary<string, Material>();
		foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
		{
			foreach (Material m in r.sharedMaterials)
			{
				// Spaces became underscores on the way through the OBJ ("m_terc 1" -> "m_terc_1")
				string key = (m != null) ? m.name.Replace(' ', '_') : null;
				if (key != null && !byName.ContainsKey(key))
				{
					byName.Add(key, m);
				}
			}
		}
		for (int i = 0; i < result.Length; i++)
		{
			if (result[i] == null)
			{
				continue;
			}
			string name = result[i].name;
			int dot = name.IndexOf('.');
			if (dot > 0)
			{
				name = name.Substring(0, dot); // "m_bossl05.001" from Blender
			}
			name = name.Replace(' ', '_');
			Material match;
			if (byName.TryGetValue(name, out match))
			{
				result[i] = match;
			}
			else
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": no game material called " + name + ", keeping the imported one");
			}
		}
		return result;
	}

	// ---- Rigid-part skins ----------------------------------------------------------------------

	private static Mesh s_EmptyMesh;

	private static void RemoveRigidParts(AgentHuman player)
	{
		PlayerRigidSkin rigid = player.GetComponent<PlayerRigidSkin>();
		if (rigid != null)
		{
			rigid.RemoveParts();
			Object.Destroy(rigid);
		}
	}

	// Where one rigid part goes on the player: its bone, and its local placement under that bone
	public class RigidPlacement
	{
		public RigidPart Part;

		public Transform Source; // the part in the skin's prefab

		public int Bone; // index into the player's bones / bind poses

		public Vector3 LocalPosition;

		public Quaternion LocalRotation;

		public float Scale;
	}

	// Works out every part's placement against the player's bind pose (its rest pose), given as
	// the player mesh's bones and bind poses, and the rotation from the characters' own space
	// (facing +Z) to the player's mesh space. Also used by the editor's MongoMan exporter.
	public static List<RigidPlacement> ComputeRigidPlacements(Skin skin, GameObject prefab, Transform[] bones, Matrix4x4[] bindPoses, Quaternion charToMesh, out Dictionary<string, Transform> source, out HashSet<string> skip)
	{
		List<RigidPlacement> placements = new List<RigidPlacement>();

		// The prefab's transforms by name, read straight from the asset (never instantiated, so
		// none of its scripts run)
		source = new Dictionary<string, Transform>();
		Transform[] sourceTransforms = prefab.GetComponentsInChildren<Transform>(true);
		for (int i = 0; i < sourceTransforms.Length; i++)
		{
			if (!source.ContainsKey(sourceTransforms[i].name))
			{
				source.Add(sourceTransforms[i].name, sourceTransforms[i]);
			}
		}

		Dictionary<string, int> boneIndex = new Dictionary<string, int>();
		for (int i = 0; i < bones.Length && i < bindPoses.Length; i++)
		{
			if (bones[i] != null && !boneIndex.ContainsKey(bones[i].name))
			{
				boneIndex.Add(bones[i].name, i);
			}
		}

		skip = new HashSet<string>();
		foreach (RigidPart part in skin.RigidParts)
		{
			skip.Add(part.Part);
			if (part.Extra != null)
			{
				foreach (string extra in part.Extra)
				{
					skip.Add(extra);
				}
			}
		}

		Vector3 forward = charToMesh * Vector3.forward;
		Vector3 up = charToMesh * Vector3.up;
		Quaternion sourceRootInv = Quaternion.Inverse(prefab.transform.rotation);
		foreach (RigidPart part in skin.RigidParts)
		{
			Transform sourcePart;
			int bone;
			if (!source.TryGetValue(part.Part, out sourcePart) || !boneIndex.TryGetValue(part.Bone, out bone))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": no part " + part.Part + " or bone " + part.Bone);
				continue;
			}
			Vector3 partFrom, partTo, boneFrom, boneTo;
			if (!SourcePoint(source, part.PartFrom, sourcePart, out partFrom) || !SourcePoint(source, part.PartTo, sourcePart, out partTo)
				|| !BindPoint(boneIndex, bindPoses, part.BoneFrom, out boneFrom) || !BindPoint(boneIndex, bindPoses, part.BoneTo, out boneTo))
			{
				Debug.LogWarning("[PlayerSkin] " + skin.Name + ": can't find the direction points for " + part.Part);
				continue;
			}
			Vector3 partAxis = (charToMesh * (sourceRootInv * (partTo - partFrom))).normalized;
			Vector3 boneAxis = (boneTo - boneFrom).normalized;

			// The part's rotation in mesh space with the player in its rest pose: its rest rotation
			// in the prefab, turned so its direction lines up with the bone's
			Quaternion fit = AxisFrame(boneAxis, forward, up) * Quaternion.Inverse(AxisFrame(partAxis, forward, up));
			Quaternion partRest = fit * charToMesh * (sourceRootInv * sourcePart.rotation);
			Quaternion boneRest = MatrixRotation(bindPoses[bone].inverse);

			RigidPlacement placement = new RigidPlacement();
			placement.Part = part;
			placement.Source = sourcePart;
			placement.Bone = bone;
			placement.LocalRotation = Quaternion.Inverse(boneRest) * partRest * Quaternion.Euler(part.Tweak);
			placement.LocalPosition = Quaternion.Inverse(boneRest) * (boneAxis * part.AxisOffset);
			placement.Scale = skin.RigidScale * part.ScaleMul;
			placements.Add(placement);
		}
		return placements;
	}

	// An Extra object's placement under its part, keeping its place relative to the part in the prefab
	public static void ExtraLocalTransform(Transform part, Transform extra, out Vector3 position, out Quaternion rotation, out Vector3 scale)
	{
		position = part.InverseTransformPoint(extra.position);
		rotation = Quaternion.Inverse(part.rotation) * extra.rotation;
		Vector3 a = extra.lossyScale;
		Vector3 b = part.lossyScale;
		scale = new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
	}

	// Whether a child object is copied along with its part
	public static bool CopyChild(string name, HashSet<string> skip)
	{
		return !skip.Contains(name) && !IsRigidSkip(name);
	}

	public static int FindSkin(string name)
	{
		for (int i = 0; i < Skins.Length; i++)
		{
			if (Skins[i].Name == name)
			{
				return i;
			}
		}
		return -1;
	}

	private static bool ApplyRigid(AgentHuman player, SkinnedMeshRenderer renderer, OriginalModel original, Skin skin)
	{
		GameObject prefab = Resources.Load(skin.PrefabResource, typeof(GameObject)) as GameObject;
		if (prefab == null)
		{
			Debug.LogWarning("[PlayerSkin] Can't load " + skin.PrefabResource);
			return false;
		}
		// The animated pose changes every frame, so the player's bind pose comes from its own mesh
		Quaternion charToMesh = Quaternion.Inverse(renderer.transform.rotation) * player.Transform.rotation;
		Dictionary<string, Transform> source;
		HashSet<string> skip;
		List<RigidPlacement> placements = ComputeRigidPlacements(skin, prefab, original.Bones, original.Mesh.bindposes, charToMesh, out source, out skip);

		PlayerRigidSkin rigid = player.gameObject.AddComponent<PlayerRigidSkin>();
		rigid.Source = renderer;
		int layer = renderer.gameObject.layer;
		foreach (RigidPlacement placement in placements)
		{
			GameObject copy = CopyPart(placement.Source, skip, layer);
			Transform t = copy.transform;
			t.parent = original.Bones[placement.Bone];
			t.localRotation = placement.LocalRotation;
			t.localPosition = placement.LocalPosition;
			t.localScale = Vector3.one * placement.Scale;
			if (placement.Part.Extra != null)
			{
				foreach (string extraName in placement.Part.Extra)
				{
					Transform extra;
					if (!source.TryGetValue(extraName, out extra))
					{
						continue;
					}
					GameObject extraCopy = CopyPart(extra, skip, layer);
					Transform e = extraCopy.transform;
					e.parent = t;
					Vector3 position, scale;
					Quaternion rotation;
					ExtraLocalTransform(placement.Source, extra, out position, out rotation, out scale);
					e.localPosition = position;
					e.localRotation = rotation;
					e.localScale = scale;
				}
			}
			rigid.Parts.Add(copy);
		}
		rigid.CollectRenderers();

		// Hide the player's own mesh but keep its renderer (see PlayerRigidSkin)
		if (s_EmptyMesh == null)
		{
			s_EmptyMesh = new Mesh();
			s_EmptyMesh.name = "EmptySkin";
		}
		renderer.sharedMesh = s_EmptyMesh;
		renderer.bones = new Transform[0];
		renderer.rootBone = original.RootBone;
		renderer.localBounds = original.LocalBounds;
		renderer.sharedMaterials = original.Materials;
		player.DiffuseMaterial = original.DiffuseMaterial;
		return true;
	}

	// A point in the boss prefab: a transform's position, or "#" for the centre of 'self's mesh
	private static bool SourcePoint(Dictionary<string, Transform> source, string name, Transform self, out Vector3 point)
	{
		point = Vector3.zero;
		if (name == "#")
		{
			MeshFilter filter = self.GetComponent<MeshFilter>();
			if (filter == null || filter.sharedMesh == null)
			{
				return false;
			}
			point = self.TransformPoint(filter.sharedMesh.bounds.center);
			return true;
		}
		Transform t;
		if (!source.TryGetValue(name, out t))
		{
			return false;
		}
		point = t.position;
		return true;
	}

	// A bone's position in the player's mesh space in the bind pose
	private static bool BindPoint(Dictionary<string, int> boneIndex, Matrix4x4[] bindPoses, string name, out Vector3 point)
	{
		point = Vector3.zero;
		int index;
		if (!boneIndex.TryGetValue(name, out index))
		{
			return false;
		}
		point = bindPoses[index].inverse.GetColumn(3);
		return true;
	}

	private static Quaternion MatrixRotation(Matrix4x4 m)
	{
		return Quaternion.LookRotation(((Vector3)m.GetColumn(2)).normalized, ((Vector3)m.GetColumn(1)).normalized);
	}

	// A frame whose Z is 'axis', twisted so its Y leans toward the character's facing (or up, when
	// the axis points almost straight forward)
	private static Quaternion AxisFrame(Vector3 axis, Vector3 forward, Vector3 up)
	{
		Vector3 lean = forward - Vector3.Dot(forward, axis) * axis;
		if (lean.sqrMagnitude < 0.01f)
		{
			lean = up - Vector3.Dot(up, axis) * axis;
		}
		return Quaternion.LookRotation(axis, lean.normalized);
	}

	// A plain copy of a boss part (mesh, materials and children; no scripts, colliders or effects)
	private static GameObject CopyPart(Transform source, HashSet<string> skip, int layer)
	{
		GameObject copy = new GameObject(RigidPartPrefix + source.name);
		copy.layer = layer;
		MeshFilter filter = source.GetComponent<MeshFilter>();
		MeshRenderer meshRenderer = source.GetComponent<MeshRenderer>();
		if (filter != null && filter.sharedMesh != null && meshRenderer != null)
		{
			copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
			MeshRenderer r = copy.AddComponent<MeshRenderer>();
			r.sharedMaterials = meshRenderer.sharedMaterials;
			r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			r.receiveShadows = false;
			r.enabled = meshRenderer.enabled;
		}
		foreach (Transform child in source)
		{
			if (!CopyChild(child.name, skip))
			{
				continue;
			}
			GameObject childCopy = CopyPart(child, skip, layer);
			Transform c = childCopy.transform;
			c.parent = copy.transform;
			c.localPosition = child.localPosition;
			c.localRotation = child.localRotation;
			c.localScale = child.localScale;
		}
		return copy;
	}

	private static bool IsRigidSkip(string name)
	{
		for (int i = 0; i < s_RigidSkip.Length; i++)
		{
			if (name.StartsWith(s_RigidSkip[i]))
			{
				return true;
			}
		}
		return false;
	}

	// Adds 'boneName' under the player's 'parentName' bone, in the rest pose the mesh was bound with
	private static bool AddExtraBone(Skin skin, string boneName, string parentName, string[] boneNames, Matrix4x4[] bindPoses, Dictionary<string, Transform> playerBones)
	{
		if (playerBones.ContainsKey(boneName))
		{
			return true;
		}
		Transform parent;
		int boneIndex = System.Array.IndexOf(boneNames, boneName);
		int parentIndex = System.Array.IndexOf(boneNames, parentName);
		if (boneIndex < 0 || parentIndex < 0 || !playerBones.TryGetValue(parentName, out parent))
		{
			Debug.LogWarning("[PlayerSkin] " + skin.Name + ": can't add bone " + boneName + " under " + parentName);
			return false;
		}
		// Bind poses are each bone's world-to-local matrix at bind time, so the bone's local
		// transform relative to its parent is parentBindPose * inverse(boneBindPose)
		Matrix4x4 local = bindPoses[parentIndex] * bindPoses[boneIndex].inverse;
		GameObject go = new GameObject(boneName);
		Transform bone = go.transform;
		bone.parent = parent;
		bone.localPosition = local.GetColumn(3);
		bone.localRotation = Quaternion.LookRotation(local.GetColumn(2), local.GetColumn(1));
		bone.localScale = Vector3.one;
		playerBones.Add(boneName, bone);
		return true;
	}
}
