using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Replaces the geometry inside an existing mesh asset (.asset) with the mesh from a model file
// (e.g. an OBJ re-exported from Blender), keeping the asset itself - and its GUID - so every
// MeshCollider and MeshFilter that uses it picks up the new shape. Nothing in the scenes changes.
//
//   Tools > Mesh > Fix Lift Collider (level 04)
//       01_LIFT_kolize.asset <- level_04_OBJExport/01_LIFT_kolize_FixeCollider.obj
//   Tools > Mesh > Copy Selected Model Mesh Into Selected Mesh Asset
//       select a model (or a mesh inside one) and a .asset mesh in the Project window, then run it
//
// The old and new bounds are logged so you can check the replacement lines up (a shift or a mirror
// would show there). Undo isn't available for asset contents: Git has the original.
public static class MeshAssetReplacer
{
	private const string LiftTarget = "Assets/Mesh/01_LIFT_kolize.asset";

	private const string LiftSource = "Assets/level_04_OBJExport/01_LIFT_kolize_FixeCollider.obj";

	[MenuItem("Tools/Mesh/Fix Lift Collider (level 04)")]
	private static void FixLiftCollider()
	{
		Mesh target = AssetDatabase.LoadAssetAtPath<Mesh>(LiftTarget);
		Mesh source = FirstMesh(LiftSource);
		if (target == null || source == null)
		{
			EditorUtility.DisplayDialog("Fix Lift Collider", "Couldn't load " + (target == null ? LiftTarget : LiftSource), "OK");
			return;
		}
		Replace(source, target);
	}

	[MenuItem("Tools/Mesh/Copy Selected Model Mesh Into Selected Mesh Asset")]
	private static void CopySelected()
	{
		Mesh source = null;
		Mesh target = null;
		foreach (Object o in Selection.objects)
		{
			string path = AssetDatabase.GetAssetPath(o);
			if (path.EndsWith(".asset"))
			{
				target = AssetDatabase.LoadAssetAtPath<Mesh>(path);
			}
			else if (o is Mesh)
			{
				source = (Mesh)o;
			}
			else if (!string.IsNullOrEmpty(path))
			{
				source = FirstMesh(path);
			}
		}
		if (source == null || target == null)
		{
			EditorUtility.DisplayDialog("Copy Mesh", "Select one model (or mesh) and one .asset mesh in the Project window.", "OK");
			return;
		}
		Replace(source, target);
	}

	private static Mesh FirstMesh(string path)
	{
		foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
		{
			if (o is Mesh)
			{
				return (Mesh)o;
			}
		}
		return null;
	}

	private static void Replace(Mesh source, Mesh target)
	{
		string targetPath = AssetDatabase.GetAssetPath(target);
		if (!EditorUtility.DisplayDialog("Replace mesh",
			"Replace the geometry of\n" + targetPath + "\n(" + target.vertexCount + " vertices)\n\nwith " + source.name + " (" + source.vertexCount + " vertices)?\n\nEverything using this mesh will change. Git has the original.",
			"Replace", "Cancel"))
		{
			return;
		}
		Bounds before = target.bounds;

		// All submeshes become one triangle list (colliders don't use submeshes)
		List<int> triangles = new List<int>();
		for (int i = 0; i < source.subMeshCount; i++)
		{
			triangles.AddRange(source.GetTriangles(i));
		}

		target.Clear();
		target.vertices = source.vertices;
		target.triangles = triangles.ToArray();
		if (source.normals != null && source.normals.Length == source.vertexCount)
		{
			target.normals = source.normals;
		}
		else
		{
			target.RecalculateNormals();
		}
		if (source.uv != null && source.uv.Length == source.vertexCount)
		{
			target.uv = source.uv;
		}
		target.RecalculateBounds();
		EditorUtility.SetDirty(target);
		AssetDatabase.SaveAssets();

		Bounds after = target.bounds;
		Debug.Log(string.Format("[MeshAssetReplacer] {0}: now {1} vertices, {2} triangles\n  bounds before: centre {3}, size {4}\n  bounds after:  centre {5}, size {6}",
			targetPath, target.vertexCount, triangles.Count / 3, before.center.ToString("F3"), before.size.ToString("F3"), after.center.ToString("F3"), after.size.ToString("F3")));
		if ((before.center - after.center).magnitude > 0.1f || (before.size - after.size).magnitude > 0.2f)
		{
			Debug.LogWarning("[MeshAssetReplacer] The new mesh's bounds differ noticeably from the old one's. Check it lines up in the scene (an axis flip or offset from the export would show here).");
		}
	}
}
