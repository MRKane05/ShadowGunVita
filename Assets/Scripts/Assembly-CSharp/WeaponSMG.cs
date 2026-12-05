using UnityEngine;

[AddComponentMenu("Weapons/WeaponSMG")]
public class WeaponSMG : WeaponBase
{
	private void Awake()
	{
		Initialize(E_WeaponType.SMG, E_ProjectileType.SMG);
		base.IsPlayerWeapon = true;
		// Sniper: zoomed view, slow single shots, much more damage, almost no spread, 3 rounds a shot
		SetFireModes(new FireMode("SMG"), new FireMode("SNIPER")
		{
			FireTimeMul = 7f,
			DamageMul = 6f,
			DispersionMul = 0.05f,
			AmmoPerShot = 3,
			ZoomFov = 28f,
			Pitch = 0.8f // heavier
		});
	}
}
