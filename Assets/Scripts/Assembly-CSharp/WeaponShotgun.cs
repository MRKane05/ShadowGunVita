using UnityEngine;

[AddComponentMenu("Weapons/WeaponShotgun")]
public class WeaponShotgun : WeaponBase
{
	public int ProjectilesPerShot = 8;

	private void Awake()
	{
		Initialize(E_WeaponType.Shotgun, E_ProjectileType.Shotgun);
		base.IsPlayerWeapon = true;
		// SHOTGUN: the original.
		// WIDE: 1.5x the pellets in double the spread. Up to 1.5x damage point blank, but each pellet
		//   loses damage from 3 m, down to a quarter at 10 m. A bit slower to cycle.
		// FOCUSED: a tight spread that lands at range, but each pellet does 0.7x damage.
		SetFireModes(new FireMode("SHOTGUN"), new FireMode("WIDE")
		{
			ProjectileCountMul = 1.5f,
			DispersionMul = 2f,
			FireTimeMul = 1.2f,
			FalloffStart = 3f,
			FalloffEnd = 10f,
			FalloffMinMul = 0.25f,
			Pitch = 0.85f
		}, new FireMode("FOCUSED")
		{
			DispersionMul = 0.35f,
			DamageMul = 0.7f,
			Pitch = 1.15f
		});
	}

	protected override void SpawnProjectile(Vector3 direction)
	{
		int pellets = (base.CurrentFireMode == null) ? ProjectilesPerShot : Mathf.RoundToInt(ProjectilesPerShot * base.CurrentFireMode.ProjectileCountMul);
		float dispersion = base.ModeDispersion;
		Projectile.InitSettings settings = base.CurrentProjSettings;
		settings.Agent = Owner;
		for (int i = 0; i < pellets; i++)
		{
			float num = ((!Owner.IsPlayer || !Owner.IsInCover) ? dispersion : (dispersion * 0.5f));
			Temp.SetLookRotation(direction);
			Temp.eulerAngles = new Vector3(Temp.eulerAngles.x + Random.Range(0f - num, num), Temp.eulerAngles.y + Random.Range(0f - num, num), 0f);
			ProjectileManager.Instance.SpawnProjectile(base.ProjectileType, ShotOrigin, Temp * Vector3.forward, settings);
		}
	}
}
