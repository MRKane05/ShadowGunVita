using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools > Skins > Export MongoMan for Blender
//
// Writes MongoMan's parts, already placed on the player's rest (bind) pose, as a kit for skinning
// him in Blender. Output goes to <project>/SkinExport/MongoMan (outside Assets, so Unity ignores it):
//   MongoMan_parts.obj/.mtl  one object per mesh, named "<player bone>__<part>"
//   PlayerReference.obj      the player's own mesh in the same pose, to check the fit against
//   skeleton.json            the player's bones (name, parent, rest position) in Blender's axes
//   build_armature.py        run in Blender: imports both OBJs, builds the armature from
//                            skeleton.json and binds every part 100% to its bone
//   textures                 copied beside the .mtl
//
// Everything is in the player's own space: metres, origin at its feet, facing forward. The OBJ
// files follow the usual Y-up right-handed convention (Unity's X is mirrored); build_armature.py
// imports them with matching axis settings, so the parts, reference and armature line up.
public static class RigidSkinExporter
{
	private const string PlayerPrefabPath = "Assets/Preabs/Player.prefab";

	private const string SkinName = "MongoMan";

	[MenuItem("Tools/Skins/Export MongoMan for Blender")]
	private static void ExportMongoMan()
	{
		PlayerSkins.Skin skin = PlayerSkins.MongoManRigid;
		GameObject prefab = Resources.Load(skin.PrefabResource, typeof(GameObject)) as GameObject;
		GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
		if (prefab == null || player == null)
		{
			Debug.LogError("[RigidSkinExporter] Can't load " + skin.PrefabResource + " or " + PlayerPrefabPath);
			return;
		}
		SkinnedMeshRenderer playerRenderer = player.GetComponentInChildren<SkinnedMeshRenderer>(true);
		if (playerRenderer == null || playerRenderer.sharedMesh == null)
		{
			Debug.LogError("[RigidSkinExporter] The player prefab has no skinned mesh");
			return;
		}

		Transform root = player.transform;
		Transform[] bones = playerRenderer.bones;
		Matrix4x4[] bindPoses = playerRenderer.sharedMesh.bindposes;
		// The bind pose is in the space the mesh was bound in, which isn't lined up with the player
		// prefab (the renderer's transform plays no part in skinning, so it can differ). Line it up
		// through the pelvis instead: put the bind-pose pelvis where the prefab's pelvis stands, so
		// the export comes out upright and facing forward.
		int pelvisIndex = System.Array.FindIndex(bones, bone => bone != null && bone.name == "pelvis");
		if (pelvisIndex < 0 || pelvisIndex >= bindPoses.Length)
		{
			Debug.LogError("[RigidSkinExporter] The player's skinned mesh has no pelvis bone");
			return;
		}
		Matrix4x4 meshToRoot = root.worldToLocalMatrix * bones[pelvisIndex].localToWorldMatrix * bindPoses[pelvisIndex];
		Quaternion charToMesh = Quaternion.LookRotation(meshToRoot.inverse.MultiplyVector(Vector3.forward), meshToRoot.inverse.MultiplyVector(Vector3.up));

		Dictionary<string, Transform> source;
		HashSet<string> skip;
		List<PlayerSkins.RigidPlacement> placements = PlayerSkins.ComputeRigidPlacements(skin, prefab, bones, bindPoses, charToMesh, out source, out skip);

		string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath), "SkinExport/" + SkinName).Replace("\\", "/");
		Directory.CreateDirectory(folder);

		// --- the parts --------------------------------------------------------------------------
		ObjWriter parts = new ObjWriter(SkinName + "_parts.mtl");
		foreach (PlayerSkins.RigidPlacement placement in placements)
		{
			string boneName = bones[placement.Bone].name;
			Matrix4x4 partMatrix = meshToRoot * bindPoses[placement.Bone].inverse
				* Matrix4x4.TRS(placement.LocalPosition, placement.LocalRotation, Vector3.one * placement.Scale);
			WritePartTree(parts, boneName, placement.Source, partMatrix, skip);
			if (placement.Part.Extra != null)
			{
				foreach (string extraName in placement.Part.Extra)
				{
					Transform extra;
					if (!source.TryGetValue(extraName, out extra))
					{
						continue;
					}
					Vector3 position, scale;
					Quaternion rotation;
					PlayerSkins.ExtraLocalTransform(placement.Source, extra, out position, out rotation, out scale);
					WritePartTree(parts, boneName, extra, partMatrix * Matrix4x4.TRS(position, rotation, scale), skip);
				}
			}
		}
		File.WriteAllText(folder + "/" + SkinName + "_parts.obj", parts.Obj.ToString());
		File.WriteAllText(folder + "/" + SkinName + "_parts.mtl", parts.WriteMtl(folder));

		// --- the player's own mesh in its bind pose (its vertices are already in that pose) ------
		ObjWriter reference = new ObjWriter("PlayerReference.mtl");
		reference.AddMesh("PlayerReference", playerRenderer.sharedMesh, playerRenderer.sharedMaterials, meshToRoot);
		File.WriteAllText(folder + "/PlayerReference.obj", reference.Obj.ToString());
		File.WriteAllText(folder + "/PlayerReference.mtl", reference.WriteMtl(folder));

		// --- skeleton ----------------------------------------------------------------------------
		StringBuilder json = new StringBuilder();
		json.Append("{\n  \"bones\": [\n");
		HashSet<Transform> boneSet = new HashSet<Transform>(bones);
		for (int i = 0; i < bones.Length && i < bindPoses.Length; i++)
		{
			Vector3 p = meshToRoot.MultiplyPoint3x4(bindPoses[i].inverse.GetColumn(3));
			Vector3 b = ToBlender(p);
			Transform parent = bones[i].parent;
			string parentName = (parent != null && boneSet.Contains(parent)) ? parent.name : "";
			json.AppendFormat(CultureInfo.InvariantCulture, "    {{\"name\": \"{0}\", \"parent\": \"{1}\", \"head\": [{2:0.######}, {3:0.######}, {4:0.######}]}}{5}\n",
				bones[i].name, parentName, b.x, b.y, b.z, (i < bones.Length - 1) ? "," : "");
		}
		json.Append("  ]\n}\n");
		File.WriteAllText(folder + "/skeleton.json", json.ToString());

		string script = Path.Combine(Application.dataPath, "Editor/RigidSkinExporter_blender.py.txt");
		if (File.Exists(script))
		{
			File.Copy(script, folder + "/build_armature.py", true);
		}
		else
		{
			Debug.LogWarning("[RigidSkinExporter] Missing " + script);
		}

		Debug.Log("[RigidSkinExporter] " + SkinName + ": " + parts.ObjectCount + " part meshes written to " + folder);
		EditorUtility.RevealInFinder(folder + "/skeleton.json");
	}

	// Writes 'node' (if it has a mesh) and its copied children, as PlayerSkins.CopyPart would copy them
	private static void WritePartTree(ObjWriter obj, string boneName, Transform node, Matrix4x4 matrix, HashSet<string> skip)
	{
		MeshFilter filter = node.GetComponent<MeshFilter>();
		MeshRenderer renderer = node.GetComponent<MeshRenderer>();
		if (filter != null && filter.sharedMesh != null && renderer != null)
		{
			obj.AddMesh(boneName + "__" + node.name, filter.sharedMesh, renderer.sharedMaterials, matrix);
		}
		foreach (Transform child in node)
		{
			if (PlayerSkins.CopyChild(child.name, skip))
			{
				WritePartTree(obj, boneName, child, matrix * Matrix4x4.TRS(child.localPosition, child.localRotation, child.localScale), skip);
			}
		}
	}

	// Player space (Unity, metres) to Blender's Z-up axes, matching an OBJ imported with forward -Z, up Y
	private static Vector3 ToBlender(Vector3 unity)
	{
		return new Vector3(-unity.x, -unity.z, unity.y);
	}

	private class ObjWriter
	{
		public StringBuilder Obj = new StringBuilder();

		public int ObjectCount;

		private string m_MtlName;

		private int m_VertexBase = 1;

		private Dictionary<string, Material> m_Materials = new Dictionary<string, Material>();

		private HashSet<string> m_ObjectNames = new HashSet<string>();

		public ObjWriter(string mtlName)
		{
			m_MtlName = mtlName;
			Obj.Append("# Exported by RigidSkinExporter (Shadowgun Vita)\n");
			Obj.Append("mtllib ").Append(mtlName).Append('\n');
		}

		public void AddMesh(string name, Mesh mesh, Material[] materials, Matrix4x4 matrix)
		{
			string objectName = name;
			for (int n = 2; m_ObjectNames.Contains(objectName); n++)
			{
				objectName = name + "_" + n;
			}
			m_ObjectNames.Add(objectName);
			ObjectCount++;

			Vector3[] vertices = mesh.vertices;
			Vector3[] normals = mesh.normals;
			Vector2[] uvs = mesh.uv;
			bool hasNormals = normals != null && normals.Length == vertices.Length;
			bool hasUvs = uvs != null && uvs.Length == vertices.Length;
			Matrix4x4 normalMatrix = matrix.inverse.transpose;
			// A mirrored transform (negative scale) flips the triangles' winding; the X mirror into
			// OBJ space flips it again
			bool flip = matrix.determinant > 0f;

			CultureInfo c = CultureInfo.InvariantCulture;
			Obj.Append("o ").Append(objectName).Append('\n');
			for (int i = 0; i < vertices.Length; i++)
			{
				Vector3 v = matrix.MultiplyPoint3x4(vertices[i]);
				Obj.AppendFormat(c, "v {0:0.######} {1:0.######} {2:0.######}\n", -v.x, v.y, v.z);
			}
			if (hasUvs)
			{
				for (int i = 0; i < uvs.Length; i++)
				{
					Obj.AppendFormat(c, "vt {0:0.######} {1:0.######}\n", uvs[i].x, uvs[i].y);
				}
			}
			if (hasNormals)
			{
				for (int i = 0; i < normals.Length; i++)
				{
					Vector3 n = normalMatrix.MultiplyVector(normals[i]).normalized;
					Obj.AppendFormat(c, "vn {0:0.######} {1:0.######} {2:0.######}\n", -n.x, n.y, n.z);
				}
			}
			for (int s = 0; s < mesh.subMeshCount; s++)
			{
				Material material = (materials != null && materials.Length > 0) ? materials[Mathf.Min(s, materials.Length - 1)] : null;
				string materialName = (material != null) ? Sanitise(material.name) : "default";
				if (material != null)
				{
					m_Materials[materialName] = material;
				}
				Obj.Append("usemtl ").Append(materialName).Append('\n');
				int[] triangles = mesh.GetTriangles(s);
				for (int t = 0; t + 2 < triangles.Length; t += 3)
				{
					int a = triangles[t] + m_VertexBase;
					int b = triangles[t + 1] + m_VertexBase;
					int d = triangles[t + 2] + m_VertexBase;
					if (flip)
					{
						int swap = b;
						b = d;
						d = swap;
					}
					Obj.Append("f ").Append(Corner(a, hasUvs, hasNormals)).Append(' ').Append(Corner(b, hasUvs, hasNormals)).Append(' ').Append(Corner(d, hasUvs, hasNormals)).Append('\n');
				}
			}
			m_VertexBase += vertices.Length;
		}

		private static string Corner(int i, bool uv, bool normal)
		{
			if (uv && normal)
			{
				return i + "/" + i + "/" + i;
			}
			if (normal)
			{
				return i + "//" + i;
			}
			if (uv)
			{
				return i + "/" + i;
			}
			return i.ToString();
		}

		private static string Sanitise(string name)
		{
			return name.Replace(' ', '_');
		}

		// Writes the .mtl and copies each material's main texture beside it
		public string WriteMtl(string folder)
		{
			StringBuilder mtl = new StringBuilder();
			foreach (KeyValuePair<string, Material> pair in m_Materials)
			{
				mtl.Append("newmtl ").Append(pair.Key).Append("\nKd 1 1 1\n");
				Texture texture = pair.Value.HasProperty("_MainTex") ? pair.Value.GetTexture("_MainTex") : null;
				string texturePath = (texture != null) ? AssetDatabase.GetAssetPath(texture) : null;
				if (!string.IsNullOrEmpty(texturePath))
				{
					string fileName = Path.GetFileName(texturePath);
					string from = Path.Combine(Path.GetDirectoryName(Application.dataPath), texturePath);
					if (File.Exists(from))
					{
						File.Copy(from, folder + "/" + fileName, true);
						mtl.Append("map_Kd ").Append(fileName).Append('\n');
					}
				}
				mtl.Append('\n');
			}
			return mtl.ToString();
		}
	}
}
