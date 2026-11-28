using System.Collections.Generic;
using UnityEngine;

// Added to the player while a rigid-part skin (MongoMan) is worn; see PlayerSkins.ApplyRigid.
// The player's own skinned renderer stays in place with an empty mesh, so any game code that
// hides or shows it (cutscenes, death, spawning) still works. This keeps the rigid parts'
// visibility in step with it.
public class PlayerRigidSkin : MonoBehaviour
{
	public SkinnedMeshRenderer Source;

	public List<GameObject> Parts = new List<GameObject>();

	private List<Renderer> m_Renderers = new List<Renderer>();

	private bool m_Visible = true;

	public void CollectRenderers()
	{
		m_Renderers.Clear();
		foreach (GameObject part in Parts)
		{
			if (part != null)
			{
				m_Renderers.AddRange(part.GetComponentsInChildren<Renderer>(true));
			}
		}
		m_Visible = true;
	}

	private void LateUpdate()
	{
		bool visible = Source != null && Source.enabled && Source.gameObject.activeInHierarchy;
		if (visible == m_Visible)
		{
			return;
		}
		m_Visible = visible;
		for (int i = 0; i < m_Renderers.Count; i++)
		{
			if (m_Renderers[i] != null)
			{
				m_Renderers[i].enabled = visible;
			}
		}
	}

	public void RemoveParts()
	{
		foreach (GameObject part in Parts)
		{
			if (part != null)
			{
				part.SetActive(false); // gone this frame; Destroy happens at the end of it
				Object.Destroy(part);
			}
		}
		Parts.Clear();
		m_Renderers.Clear();
	}
}
