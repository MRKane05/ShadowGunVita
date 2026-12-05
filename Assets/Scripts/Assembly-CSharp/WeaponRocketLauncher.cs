using UnityEngine;

[AddComponentMenu("Weapons/WeaponRocketLauncher")]
public class WeaponRocketLauncher : WeaponBase
{
	private void Awake()
	{
		Initialize(E_WeaponType.RocketLauncher, E_ProjectileType.Rocket);
		base.IsPlayerWeapon = true;
		// CLUSTER: the rocket splits into impact bomblets when it hits. Damage is shared between
		// the main blast and the bomblets so the total never exceeds a standard rocket
		// (see ProjectileRocket cluster settings).
		SetFireModes(new FireMode("ROCKET"), new FireMode("CLUSTER") { ProjectileMode = ProjectileRocket.ModeCluster, Pitch = 0.85f });
	}
}
