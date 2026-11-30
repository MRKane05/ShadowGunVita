// NavMeshObjTool.cs - Unity 2018.2 editor tool: round-trip a level's navmesh through an OBJ file so its
// surface can be corrected in a 3D package (e.g. Blender 2.79) and baked back in.
//
// Menu (works on the open level scene):
//   Tools/Navigation/Export navmesh to OBJ
//       Writes <project>/NavMeshExport/<level>/<level>_navmesh.obj (outside Assets, so Unity ignores it).
//       One object per nav area, named "area_<id>_<name>" (0 Default, 2 Jump, 3 Flyer,
//       4 WalkOnlyWhenSpawn, ...). Same conventions as the MongoMan kit: metres, Y up, Unity's X
//       mirrored, so Blender's OBJ importer with Forward -Z, Up Y puts it in the right place.
//   Tools/Navigation/Rebuild navmesh from OBJ...
//       Reads a corrected OBJ, bakes a new navmesh from it with the same settings NavMeshRestore used
//       (tiny agent radius and 5 cm voxels, because the input already is the walkable surface), keeps
//       each object's area from its "area_<id>" name, saves it over the scene's navmesh asset (a backup
//       of the old one goes to NavMeshExport/<level>/backup first), assigns it and saves the scene.
//       Then it checks paths between the level's Cover points before and after, and lists any that
//       stopped connecting.
//
// Editing tips:
//   - Leave each object at the origin with no rotation or scale (or apply them before exporting).
//   - Keep the area objects separate and keep "area_<id>" at the start of their names. Blender may add
//     ".001" etc. - that's fine.
//   - Mostly move vertices up and down. Moving edges sideways changes where enemies can walk.
//   - Export from Blender as OBJ with Forward -Z, Up Y, "Selection Only" if other objects are in the
//     file, and "Objects as OBJ Objects" (or Groups) turned on. Quads and n-gons are fine.
//   - The bake works on a 5 cm grid, so edits come back accurate to about 5 cm.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class NavMeshObjTool
{
	// Bake settings: the same as NavMeshRestore (see the notes at the top of NavMeshRestore.cs)
	const float BakeAgentRadius = 0.05f;
	const float BakeAgentHeight = 0.5f;
	const float BakeAgentClimb = 0.4f;
	const float BakeAgentSlope = 60f;
	const float BakeMinRegionArea = 0.5f;
	const float BakeVoxelSize = 0.05f;
	const int BakeTileSizeVoxels = 256;
	const float BakeBoundsMargin = 2f;

	const int MaxPathPairs = 300;
	const float SampleDistance = 2f;

	static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	static string ProjectRoot
	{
		get { return Path.GetDirectoryName(Application.dataPath).Replace('\\', '/'); }
	}

	static string ExportFolder(string level)
	{
		return ProjectRoot + "/NavMeshExport/" + level;
	}

	// ------------------------------------------------------------------ export

	[MenuItem("Tools/Navigation/Export navmesh to OBJ")]
	static void ExportOpenScene()
	{
		Scene scene = SceneManager.GetActiveScene();
		if (string.IsNullOrEmpty(scene.path))
		{
			EditorUtility.DisplayDialog("Export navmesh", "Open a saved level scene first.", "OK");
			return;
		}
		string level = Path.GetFileNameWithoutExtension(scene.path);
		NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
		if (tri.indices == null || tri.indices.Length == 0)
		{
			EditorUtility.DisplayDialog("Export navmesh", level + " has no navmesh loaded.", "OK");
			return;
		}

		// Split the triangles by area, each area with its own vertex list
		SortedDictionary<int, List<int>> trianglesByArea = new SortedDictionary<int, List<int>>();
		int triangleCount = tri.indices.Length / 3;
		for (int t = 0; t < triangleCount; t++)
		{
			int area = (tri.areas != null && t < tri.areas.Length) ? tri.areas[t] : 0;
			List<int> list;
			if (!trianglesByArea.TryGetValue(area, out list))
			{
				list = new List<int>();
				trianglesByArea.Add(area, list);
			}
			list.Add(t);
		}

		StringBuilder obj = new StringBuilder();
		obj.Append("# Navmesh of ").Append(level).Append(", exported by NavMeshObjTool\n");
		obj.Append("# Metres, Y up, Unity X mirrored. Import in Blender with Forward -Z, Up Y.\n");
		obj.Append("# Keep 'area_<id>' at the start of each object's name.\n");
		int vertexBase = 1;
		StringBuilder summary = new StringBuilder();
		foreach (KeyValuePair<int, List<int>> group in trianglesByArea)
		{
			Dictionary<int, int> remap = new Dictionary<int, int>();
			List<Vector3> verts = new List<Vector3>();
			List<int> faces = new List<int>();
			foreach (int t in group.Value)
			{
				for (int k = 0; k < 3; k++)
				{
					int source = tri.indices[t * 3 + k];
					int local;
					if (!remap.TryGetValue(source, out local))
					{
						local = verts.Count;
						remap.Add(source, local);
						verts.Add(tri.vertices[source]);
					}
					faces.Add(local);
				}
			}
			string objectName = "area_" + group.Key + "_" + SafeName(AreaName(group.Key));
			obj.Append("o ").Append(objectName).Append('\n');
			foreach (Vector3 v in verts)
			{
				obj.AppendFormat(Inv, "v {0:0.######} {1:0.######} {2:0.######}\n", -v.x, v.y, v.z);
			}
			// Mirroring X reverses the winding, so swap two corners to keep the faces pointing up
			for (int f = 0; f + 2 < faces.Count; f += 3)
			{
				obj.Append("f ").Append(faces[f] + vertexBase).Append(' ').Append(faces[f + 2] + vertexBase).Append(' ').Append(faces[f + 1] + vertexBase).Append('\n');
			}
			vertexBase += verts.Count;
			summary.Append("  ").Append(objectName).Append(": ").Append(faces.Count / 3).Append(" triangles\n");
		}

		string folder = ExportFolder(level);
		Directory.CreateDirectory(folder);
		string path = folder + "/" + level + "_navmesh.obj";
		File.WriteAllText(path, obj.ToString());
		Debug.Log("[NavMeshObjTool] exported " + triangleCount + " triangles to " + path + "\n" + summary);
		EditorUtility.RevealInFinder(path);
	}

	// ------------------------------------------------------------------ rebuild

	[MenuItem("Tools/Navigation/Rebuild navmesh from OBJ...")]
	static void RebuildOpenScene()
	{
		Scene scene = SceneManager.GetActiveScene();
		if (string.IsNullOrEmpty(scene.path))
		{
			EditorUtility.DisplayDialog("Rebuild navmesh", "Open a saved level scene first.", "OK");
			return;
		}
		if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
		{
			return;
		}
		string level = Path.GetFileNameWithoutExtension(scene.path);
		string folder = ExportFolder(level);
		string objPath = EditorUtility.OpenFilePanel("Corrected navmesh OBJ for " + level, Directory.Exists(folder) ? folder : ProjectRoot, "obj");
		if (string.IsNullOrEmpty(objPath))
		{
			return;
		}

		StringBuilder report = new StringBuilder();
		report.Append("Rebuild ").Append(level).Append(" from ").Append(objPath).Append('\n');

		// Read the OBJ into one mesh per area
		Dictionary<int, List<Vector3>> areaVerts;
		Dictionary<int, List<int>> areaTris;
		string error;
		if (!ReadObj(objPath, report, out areaVerts, out areaTris, out error))
		{
			EditorUtility.DisplayDialog("Rebuild navmesh", error, "OK");
			return;
		}

		// Paths between Cover points on the current navmesh, to compare with afterwards
		List<Vector3> covers = FindCoverPositions();
		List<int[]> pairs = MakePairs(covers.Count);
		bool[] before = TestPaths(covers, pairs);

		// Bake
		List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
		List<Mesh> tempMeshes = new List<Mesh>();
		Bounds bounds = new Bounds();
		bool boundsSet = false;
		foreach (KeyValuePair<int, List<Vector3>> pair in areaVerts)
		{
			Mesh mesh = new Mesh();
			mesh.name = level + "_area" + pair.Key;
			if (pair.Value.Count > 65000)
			{
				mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
			}
			mesh.SetVertices(pair.Value);
			mesh.SetTriangles(areaTris[pair.Key], 0);
			mesh.RecalculateBounds();
			tempMeshes.Add(mesh);
			if (!boundsSet)
			{
				bounds = mesh.bounds;
				boundsSet = true;
			}
			else
			{
				bounds.Encapsulate(mesh.bounds);
			}
			NavMeshBuildSource source = new NavMeshBuildSource();
			source.shape = NavMeshBuildSourceShape.Mesh;
			source.sourceObject = mesh;
			source.transform = Matrix4x4.identity;
			source.area = pair.Key;
			sources.Add(source);
			report.Append("  area ").Append(pair.Key).Append(" (").Append(AreaName(pair.Key)).Append("): ")
				.Append(areaTris[pair.Key].Count / 3).Append(" triangles\n");
		}
		bounds.Expand(BakeBoundsMargin * 2f);
		NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
		settings.agentRadius = BakeAgentRadius;
		settings.agentHeight = BakeAgentHeight;
		settings.agentClimb = BakeAgentClimb;
		settings.agentSlope = BakeAgentSlope;
		settings.minRegionArea = BakeMinRegionArea;
		settings.overrideVoxelSize = true;
		settings.voxelSize = BakeVoxelSize;
		settings.overrideTileSize = true;
		settings.tileSize = BakeTileSizeVoxels;
		EditorUtility.DisplayProgressBar("Rebuild navmesh", level + ": baking", 0.3f);
		NavMeshData data;
		try
		{
			data = UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
		}
		finally
		{
			EditorUtility.ClearProgressBar();
			foreach (Mesh m in tempMeshes)
			{
				Object.DestroyImmediate(m);
			}
		}
		if (data == null)
		{
			EditorUtility.DisplayDialog("Rebuild navmesh", "The bake failed (BuildNavMeshData returned nothing).", "OK");
			return;
		}
		data.name = "NavMesh";

		// Save over the scene's navmesh asset, after backing it up
		Object settingsObject = UnityEditor.AI.NavMeshBuilder.navMeshSettingsObject;
		SerializedObject navSettings = (settingsObject != null) ? new SerializedObject(settingsObject) : null;
		SerializedProperty dataProperty = (navSettings != null) ? navSettings.FindProperty("m_NavMeshData") : null;
		if (dataProperty == null)
		{
			EditorUtility.DisplayDialog("Rebuild navmesh", "Can't find the scene's navmesh settings.", "OK");
			return;
		}
		string assetPath = (dataProperty.objectReferenceValue != null) ? AssetDatabase.GetAssetPath(dataProperty.objectReferenceValue) : "";
		if (string.IsNullOrEmpty(assetPath))
		{
			if (!AssetDatabase.IsValidFolder("Assets/" + level))
			{
				AssetDatabase.CreateFolder("Assets", level);
			}
			assetPath = "Assets/" + level + "/NavMesh.asset";
		}
		string fullAssetPath = ProjectRoot + "/" + assetPath;
		if (File.Exists(fullAssetPath))
		{
			string backupFolder = folder + "/backup";
			Directory.CreateDirectory(backupFolder);
			string backup = backupFolder + "/NavMesh_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".asset";
			File.Copy(fullAssetPath, backup, true);
			report.Append("backup: ").Append(backup).Append('\n');
			AssetDatabase.DeleteAsset(assetPath);
		}
		AssetDatabase.CreateAsset(data, assetPath);
		AssetDatabase.SaveAssets();
		dataProperty.objectReferenceValue = data;
		navSettings.ApplyModifiedPropertiesWithoutUndo();
		EditorSceneManager.MarkSceneDirty(scene);
		EditorSceneManager.SaveScene(scene);
		report.Append("asset: ").Append(assetPath).Append(", scene saved\n");

		// Reopen so the new navmesh is the loaded one, then compare paths
		string scenePath = scene.path;
		EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
		covers = FindCoverPositions();
		bool[] after = TestPaths(covers, pairs);
		int connectedBefore = 0;
		int connectedAfter = 0;
		List<string> broken = new List<string>();
		for (int i = 0; i < pairs.Count; i++)
		{
			if (before[i])
			{
				connectedBefore++;
			}
			if (after[i])
			{
				connectedAfter++;
			}
			if (before[i] && !after[i] && broken.Count < 20)
			{
				Vector3 a = covers[pairs[i][0]];
				Vector3 b = covers[pairs[i][1]];
				broken.Add(string.Format(Inv, "  ({0:F1}, {1:F1}, {2:F1}) -> ({3:F1}, {4:F1}, {5:F1})", a.x, a.y, a.z, b.x, b.y, b.z));
			}
		}
		report.Append("cover paths: ").Append(connectedBefore).Append(" of ").Append(pairs.Count).Append(" connected before, ")
			.Append(connectedAfter).Append(" after\n");
		foreach (string line in broken)
		{
			report.Append(line).Append('\n');
		}
		File.WriteAllText(folder + "/rebuild_report.txt", report.ToString());
		Debug.Log("[NavMeshObjTool] " + report);
		string message = "New navmesh saved to " + assetPath + ".\n\nCover point paths: " + connectedBefore + " connected before, " + connectedAfter + " after.";
		if (broken.Count > 0)
		{
			message += "\n\nSome paths no longer connect - see NavMeshExport/" + level + "/rebuild_report.txt. The old navmesh is in the backup folder there.";
		}
		EditorUtility.DisplayDialog("Rebuild navmesh", message, "OK");
	}

	// Reads OBJ objects/groups named "area_<id>..." into per-area vertex and triangle lists (in Unity's
	// axes). Faces are fan-triangulated, and any face pointing down is flipped, since everything in a
	// navmesh source is floor.
	static bool ReadObj(string path, StringBuilder report, out Dictionary<int, List<Vector3>> areaVerts, out Dictionary<int, List<int>> areaTris, out string error)
	{
		areaVerts = new Dictionary<int, List<Vector3>>();
		areaTris = new Dictionary<int, List<int>>();
		error = null;
		List<Vector3> positions = new List<Vector3>();
		Dictionary<int, Dictionary<int, int>> areaRemap = new Dictionary<int, Dictionary<int, int>>();
		int currentArea = 0;
		bool sawAreaName = false;
		int flipped = 0;
		string[] lines = File.ReadAllLines(path);
		foreach (string rawLine in lines)
		{
			string line = rawLine.Trim();
			if (line.Length < 2 || line[0] == '#')
			{
				continue;
			}
			string[] parts = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts[0] == "v" && parts.Length >= 4)
			{
				float x = float.Parse(parts[1], Inv);
				float y = float.Parse(parts[2], Inv);
				float z = float.Parse(parts[3], Inv);
				positions.Add(new Vector3(-x, y, z)); // undo the X mirror
			}
			else if ((parts[0] == "o" || parts[0] == "g") && parts.Length >= 2)
			{
				int area;
				if (TryParseArea(line.Substring(2).Trim(), out area))
				{
					currentArea = area;
					sawAreaName = true;
				}
			}
			else if (parts[0] == "f" && parts.Length >= 4)
			{
				List<Vector3> verts;
				List<int> tris;
				Dictionary<int, int> remap;
				if (!areaVerts.TryGetValue(currentArea, out verts))
				{
					verts = new List<Vector3>();
					tris = new List<int>();
					remap = new Dictionary<int, int>();
					areaVerts.Add(currentArea, verts);
					areaTris.Add(currentArea, tris);
					areaRemap.Add(currentArea, remap);
				}
				else
				{
					tris = areaTris[currentArea];
					remap = areaRemap[currentArea];
				}
				int[] corner = new int[parts.Length - 1];
				for (int c = 1; c < parts.Length; c++)
				{
					string token = parts[c];
					int slash = token.IndexOf('/');
					int index = int.Parse((slash >= 0) ? token.Substring(0, slash) : token, Inv);
					index = (index < 0) ? (positions.Count + index) : (index - 1);
					if (index < 0 || index >= positions.Count)
					{
						error = "The OBJ has a face that refers to a missing vertex:\n" + line;
						return false;
					}
					int local;
					if (!remap.TryGetValue(index, out local))
					{
						local = verts.Count;
						remap.Add(index, local);
						verts.Add(positions[index]);
					}
					corner[c - 1] = local;
				}
				for (int c = 1; c + 1 < corner.Length; c++)
				{
					int i0 = corner[0];
					int i1 = corner[c];
					int i2 = corner[c + 1];
					// The X mirror reversed the winding: undo it, then make sure the face points up
					int a = i0;
					int b = i2;
					int d = i1;
					Vector3 normal = Vector3.Cross(verts[b] - verts[a], verts[d] - verts[a]);
					if (normal.y < 0f)
					{
						int swap = b;
						b = d;
						d = swap;
						flipped++;
					}
					tris.Add(a);
					tris.Add(b);
					tris.Add(d);
				}
			}
		}
		if (areaVerts.Count == 0)
		{
			error = "No faces found in the OBJ.";
			return false;
		}
		if (!sawAreaName)
		{
			report.Append("note: no 'area_<id>' object names found, so everything was baked as Default (area 0)\n");
		}
		if (flipped > 0)
		{
			report.Append("note: ").Append(flipped).Append(" downward-facing triangles were flipped to face up\n");
		}
		return true;
	}

	// "area_2_Jump", "area_2_Jump.001", "area_2_Jump_area_2_Jump" (Blender's object_mesh naming) -> 2
	static bool TryParseArea(string name, out int area)
	{
		area = 0;
		int start = name.IndexOf("area_", StringComparison.OrdinalIgnoreCase);
		if (start < 0)
		{
			return false;
		}
		int i = start + 5;
		int end = i;
		while (end < name.Length && char.IsDigit(name[end]))
		{
			end++;
		}
		return end > i && int.TryParse(name.Substring(i, end - i), NumberStyles.Integer, Inv, out area);
	}

	// ------------------------------------------------------------------ helpers

	static string AreaName(int area)
	{
		try
		{
			foreach (string n in GameObjectUtility.GetNavMeshAreaNames())
			{
				if (NavMesh.GetAreaFromName(n) == area)
				{
					return n;
				}
			}
		}
		catch (Exception)
		{
		}
		return "Area" + area;
	}

	static string SafeName(string name)
	{
		StringBuilder sb = new StringBuilder();
		foreach (char ch in name)
		{
			sb.Append(char.IsLetterOrDigit(ch) ? ch : '_');
		}
		return sb.ToString();
	}

	static List<Vector3> FindCoverPositions()
	{
		List<string> keys = new List<string>();
		List<Vector3> found = new List<Vector3>();
		Scene active = SceneManager.GetActiveScene();
		foreach (MonoBehaviour mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
		{
			if (mb == null || mb.GetType().Name != "Cover" || mb.gameObject.scene != active)
			{
				continue;
			}
			if ((mb.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0)
			{
				continue;
			}
			Vector3 p = mb.transform.position;
			keys.Add(string.Format(Inv, "{0}|{1:F3}|{2:F3}|{3:F3}", mb.gameObject.name, p.x, p.y, p.z));
			found.Add(p);
		}
		// Sorted, so the before and after runs test the same pairs
		int[] order = new int[found.Count];
		for (int i = 0; i < order.Length; i++)
		{
			order[i] = i;
		}
		string[] keyArray = keys.ToArray();
		Array.Sort(keyArray, order, StringComparer.Ordinal);
		List<Vector3> sorted = new List<Vector3>(found.Count);
		foreach (int i in order)
		{
			sorted.Add(found[i]);
		}
		return sorted;
	}

	static List<int[]> MakePairs(int count)
	{
		List<int[]> pairs = new List<int[]>();
		if (count < 2)
		{
			return pairs;
		}
		// Every cover to the next few covers in sorted order, up to MaxPathPairs pairs
		int step = Mathf.Max(1, (count * (count - 1) / 2) / MaxPathPairs);
		int n = 0;
		for (int i = 0; i < count && pairs.Count < MaxPathPairs; i++)
		{
			for (int j = i + 1; j < count && pairs.Count < MaxPathPairs; j++)
			{
				if ((n++ % step) == 0)
				{
					pairs.Add(new int[2] { i, j });
				}
			}
		}
		return pairs;
	}

	static bool[] TestPaths(List<Vector3> covers, List<int[]> pairs)
	{
		bool[] result = new bool[pairs.Count];
		NavMeshPath path = new NavMeshPath();
		for (int i = 0; i < pairs.Count; i++)
		{
			if (pairs[i][0] >= covers.Count || pairs[i][1] >= covers.Count)
			{
				continue;
			}
			NavMeshHit from;
			NavMeshHit to;
			if (!NavMesh.SamplePosition(covers[pairs[i][0]], out from, SampleDistance, NavMesh.AllAreas))
			{
				continue;
			}
			if (!NavMesh.SamplePosition(covers[pairs[i][1]], out to, SampleDistance, NavMesh.AllAreas))
			{
				continue;
			}
			result[i] = NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
		}
		return result;
	}
}
