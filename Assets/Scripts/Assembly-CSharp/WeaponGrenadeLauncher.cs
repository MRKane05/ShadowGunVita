using UnityEngine;

[AddComponentMenu("Weapons/WeaponGrenadeLauncher")]
public class WeaponGrenadeLauncher : WeaponBase
{
	private void Awake()
	{
		Initialize(E_WeaponType.GrenadeLauncher, E_ProjectileType.Grenade);
		base.IsPlayerWeapon = true;
		// Grenade behaviour per mode (ProjectileGrenade): timed fuse (red), explode on impact (yellow),
		// stick to whatever it hits and go off shortly after (green)
		SetFireModes(new FireMode("TIMED")
		{
			ProjectileMode = 0
		}, new FireMode("IMPACT")
		{
			ProjectileMode = 1,
			Pitch = 0.85f
		}, new FireMode("STICKY")
		{
			ProjectileMode = 2,
			Pitch = 1.15f
		});
	}
}
