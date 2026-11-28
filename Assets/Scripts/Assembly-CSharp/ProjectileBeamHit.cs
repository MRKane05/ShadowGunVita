using UnityEngine;

// Never spawned by ProjectileManager or moved by physics. A beam weapon (plasma LIGHTNING) owns one,
// fills in its settings each tick and passes it to ProjectileHitDispatcher, so everything that
// reacts to projectiles (enemies, hit zones, armour, breakables, damage triggers) also reacts to
// the beam.
public class ProjectileBeamHit : Projectile
{
	public void Setup(InitSettings settings, Vector3 pos, Vector3 dir)
	{
		Settings = settings;
		m_StartPos = pos;
		base.Transform.position = pos;
		base.Transform.forward = dir;
		ignoreThisHit = false;
		ricochetThisHit = false;
	}

	public override void ProjectileUpdate()
	{
	}

	public override bool IsFinished()
	{
		return true;
	}
}
