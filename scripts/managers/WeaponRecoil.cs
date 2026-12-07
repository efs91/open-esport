using Godot;
using System;

/// <summary>
/// Recul des armes, inspiré d'Apex Legends : chaque balle d'une rafale fait monter la vue selon un motif propre à l'arme (le joueur le compense
/// en tirant la souris vers le bas). La vue ne redescend pas d'elle-même pour les armes automatiques ; les pistolets reviennent en partie.
/// Le tir suivant part dans la direction de la vue : le recul compte donc vraiment pour toucher.
/// SMG 45 ≈ R-99, AK ≈ R-301, LMG 63 ≈ Spitfire, P2020 ≈ P2020, C19 ≈ Wingman.
/// </summary>
public sealed class WeaponRecoil
{
	private sealed class Pattern
	{
		/// <summary>Montée par balle (degrés) pour les premières balles, puis ensuite.</summary>
		public float FirstUp, LaterUp;
		public int FirstShots;
		/// <summary>Écart horizontal (degrés) selon le numéro de la balle dans la rafale.</summary>
		public Func<int, float> Side = _ => 0f;
		/// <summary>Part aléatoire horizontale (± degrés).</summary>
		public float Jitter;
		/// <summary>Part du recul rendue après le tir (pistolets) et sa durée.</summary>
		public float Recover, RecoverSeconds = 0.3f;
		/// <summary>Durée sur laquelle le coup est donné (la vue est « poussée », pas téléportée).</summary>
		public float KickSeconds = 0.05f;
		/// <summary>Sans viser (tir à la hanche) : recul multiplié par ce facteur, part aléatoire comprise (1 = comme en visée).</summary>
		public float HipScale = 1f;
	}

	private static Pattern For(string item) => item switch
	{
		// R-99 : monte franchement, part à droite puis revient à gauche
		// (valeurs en visée ; à la hanche, elle s'emballe : le double, et elle tremble bien plus)
		"smg45" => new Pattern { FirstUp = 0.30f, LaterUp = 0.20f, FirstShots = 8, Jitter = 0.05f, Side = i => i < 7 ? 0.09f : i < 14 ? -0.13f : (i % 2 == 0 ? 0.08f : -0.08f), KickSeconds = 0.04f, HipScale = 2f },
		// R-301 : recul léger et régulier, un peu à gauche puis à droite
		"ak" => new Pattern { FirstUp = 0.26f, LaterUp = 0.14f, FirstShots = 5, Jitter = 0.03f, Side = i => i < 6 ? -0.04f : 0.05f, KickSeconds = 0.05f },
		// Spitfire : les premières balles montent fort, puis le tir se stabilise en oscillant
		"lmg63" => new Pattern { FirstUp = 0.55f, LaterUp = 0.11f, FirstShots = 6, Jitter = 0.04f, Side = i => i < 6 ? 0.10f : (i / 3 % 2 == 0 ? 0.07f : -0.07f), KickSeconds = 0.06f },
		// P2020 : petit coup sec, revient presque
		"p2020" => new Pattern { FirstUp = 1.0f, LaterUp = 1.0f, FirstShots = 1, Jitter = 0.25f, Recover = 0.7f, RecoverSeconds = 0.22f, KickSeconds = 0.04f },
		// Wingman : gros coup vers le haut, revient en partie
		"c19" => new Pattern { FirstUp = 2.6f, LaterUp = 2.6f, FirstShots = 1, Jitter = 0.5f, Recover = 0.6f, RecoverSeconds = 0.35f, KickSeconds = 0.06f },
		_ => null,
	};

	private readonly HeadMovement3D _head;
	private int _shot;
	private ulong _lastShotMs;
	// coup en cours, puis retour (radians restant à appliquer et vitesse par seconde)
	private float _kickPitch, _kickYaw, _kickRate;
	private float _backPitch, _backYaw, _backRate, _backDelay;

	public WeaponRecoil(HeadMovement3D head) { _head = head; }

	/// <summary>Une balle vient de partir (<paramref name="intervalMs"/> : temps entre deux balles de l'arme).</summary>
	public void Shot(string item, float intervalMs, float aim = 1f)
	{
		var p = For(item);
		if (p == null || _head == null) return;
		ulong now = Time.GetTicksMsec();
		if (_lastShotMs == 0 || now - _lastShotMs > intervalMs * 1.6f + 100f) _shot = 0;      // nouvelle rafale
		_lastShotMs = now;
		// aim : 1 en visée, 0 à la hanche (entre les deux pendant la mise en joue)
		float scale = Mathf.Lerp(p.HipScale, 1f, Mathf.Clamp(aim, 0f, 1f));
		float up = (_shot < p.FirstShots ? p.FirstUp : p.LaterUp) * scale;
		float side = p.Side(_shot) * scale + (float)GD.RandRange(-p.Jitter, p.Jitter) * scale * scale;
		_shot++;
		float pitch = Mathf.DegToRad(up), yaw = Mathf.DegToRad(side);
		// le reste du coup précédent est donné tout de suite
		if (_kickPitch != 0f || _kickYaw != 0f) _head.AddKick(_kickPitch, _kickYaw);
		_kickPitch = pitch; _kickYaw = yaw; _kickRate = 1f / Mathf.Max(0.01f, p.KickSeconds);
		if (p.Recover > 0f)
		{
			_backPitch += -pitch * p.Recover; _backYaw += -yaw * p.Recover;
			_backRate = 1f / Mathf.Max(0.01f, p.RecoverSeconds);
			_backDelay = p.KickSeconds;
		}
	}

	public void Process(float delta)
	{
		if (_head == null) return;
		if (_kickPitch != 0f || _kickYaw != 0f)
		{
			float f = Mathf.Min(1f, delta * _kickRate);
			float dp = _kickPitch * f, dy = _kickYaw * f;
			if (f >= 1f || Mathf.Abs(_kickPitch) < 1e-5f) { dp = _kickPitch; dy = _kickYaw; }
			_head.AddKick(dp, dy);
			_kickPitch -= dp; _kickYaw -= dy;
			if (Mathf.Abs(_kickPitch) < 1e-6f && Mathf.Abs(_kickYaw) < 1e-6f) { _kickPitch = 0f; _kickYaw = 0f; }
			return;
		}
		if (_backPitch == 0f && _backYaw == 0f) return;
		if (_backDelay > 0f) { _backDelay -= delta; return; }
		float g = Mathf.Min(1f, delta * _backRate * 2.5f);      // retour rapide au début, qui ralentit
		float bp = _backPitch * g, by = _backYaw * g;
		if (Mathf.Abs(_backPitch) < 2e-4f) { bp = _backPitch; by = _backYaw; }
		_head.AddKick(bp, by);
		_backPitch -= bp; _backYaw -= by;
		if (Mathf.Abs(_backPitch) < 1e-6f) { _backPitch = 0f; _backYaw = 0f; }
	}

	/// <summary>Changement d'arme, mort… : on oublie le recul en cours.</summary>
	public void Reset() { _kickPitch = _kickYaw = _backPitch = _backYaw = 0f; _shot = 0; }
}
