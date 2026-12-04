using System;
using Godot;
using Openesport.Inventory;

/// <summary>
/// Réticule du joueur, dessiné par le jeu (plus d'image) : trait clair cerné de noir, lisible sur un décor sombre comme clair.
/// <list type="bullet">
/// <item>Dynamique : les branches s'écartent quand on bouge, saute ou tire, et se resserrent à l'arrêt. L'écart de base suit la dispersion réelle de l'arme
/// (valeurs du serveur, niveau de l'arme compris) ; le mouvement n'est qu'un repère visuel, le serveur ne disperse pas davantage en courant.</item>
/// <item>Selon l'arme : croix (tir à la hanche), rond (visée aux organes de visée), carré arrondi pour les fusils à pompe (il montre la gerbe des plombs
/// et se resserre en visée), simple point au couteau ou les mains vides.</item>
/// <item>Selon la lunette, une fois en visée : anneau (holographique), flèche (holographique x2), croix fine (x4), vraie cible (x6).
/// Le viseur point rouge garde son propre point : rien n'est dessiné.</item>
/// </list>
/// </summary>
public partial class Crosshair : Control
{
	private static readonly Color Light = new Color(1f, 1f, 1f, 0.95f);
	private static readonly Color Outline = new Color(0f, 0f, 0f, 0.8f);
	private static readonly Color Arrow = new Color(0.35f, 1f, 0.4f, 1f);
	private static readonly Color ScopeInk = new Color(0.02f, 0.02f, 0.02f, 0.95f);
	private static readonly Color ScopeHalo = new Color(1f, 1f, 1f, 0.55f);
	private static readonly Color HoloRed = new Color(1f, 0.3f, 0.25f, 1f);

	/// <summary>Grappin de Tether : 0 = rien, 1 = cercle gris (rien à portée de corde), 2 = cercle bleu (une surface est à portée).</summary>
	public static int GrappleIndicator;
	private static readonly Color GrappleInRange = new Color(0.25f, 0.7f, 1f, 0.95f);
	private static readonly Color GrappleOutOfRange = new Color(0.75f, 0.75f, 0.75f, 0.55f);

	private CharacterBody3D _player;
	private WeaponManager _weapons;

	/// <summary>Écart des branches en pixels de référence (écran de 1080 de haut), lissé.</summary>
	private float _gap = 8f;
	/// <summary>Part du tir dans l'écartement (monte à chaque coup, redescend toute seule).</summary>
	private float _fireBloom;
	private ulong _lastFire;
	/// <summary>0 = réticule de hanche, 1 = réticule de lunette (suit la montée en visée).</summary>
	private float _opticBlend;

	private enum Shape { Dot, Cross, Ring, Shotgun }
	private Shape _shape = Shape.Cross;
	private string _opticId;

	public override void _Ready()
	{
		MouseFilter = MouseFilterEnum.Ignore;
		_player = GetParent() as CharacterBody3D;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		var view = GetViewportRect().Size;
		if (Size != view) Size = view;
		if (Position != Vector2.Zero) Position = Vector2.Zero;

		_weapons ??= FindWeapons(_player);
		var held = _weapons?.HeldWeapon;
		var def = _weapons?.HeldWeaponDef;
		bool aiming = _weapons?.IsAiming == true;

		// forme à la hanche / en visée sans lunette
		if (def == null || _weapons.IsMelee) _shape = Shape.Dot;
		else if (def.Pellets > 1) _shape = Shape.Shotgun;
		else _shape = aiming ? Shape.Ring : Shape.Cross;

		// réticule de lunette : il prend le relais pendant la montée en visée
		_opticId = held?.Optic?.Id;
		float opticTarget = _weapons?.OpticAimed == true ? Mathf.Clamp(_weapons.AdsBlend, 0f, 1f) : 0f;
		_opticBlend = Mathf.MoveToward(_opticBlend, opticTarget, dt * 8f);

		// écartement : dispersion réelle (convertie en pixels) + mouvement, saut et tir
		if (_weapons != null && _weapons.LastFireMs != _lastFire)
		{
			_lastFire = _weapons.LastFireMs;
			_fireBloom = Mathf.Min(1f, _fireBloom + 0.35f);
		}
		_fireBloom = Mathf.MoveToward(_fireBloom, 0f, dt * 2.5f);

		float move = 0f, air = 0f;
		if (_player != null)
		{
			var v = _player.Velocity; v.Y = 0f;
			move = Mathf.Clamp(v.Length() / 7f, 0f, 1f);
			air = _player.IsOnFloor() ? 0f : 1f;
		}
		float dynamic = 0.55f * move + 0.8f * air + 0.7f * _fireBloom;
		if (aiming) dynamic *= 0.35f;

		float spreadPx = def == null ? 0f : SpreadPixels(def.Spread(aiming) * OpenEsport.Core.Tiers.Spread((byte)Math.Max(0, held?.Tier ?? 0)));
		float target = _shape == Shape.Shotgun
			? Mathf.Max(10f, spreadPx * 0.9f) + dynamic * 22f      // bord extérieur de la gerbe
			: 5f + spreadPx + dynamic * 20f;
		_gap = Mathf.Lerp(_gap, target, 1f - Mathf.Exp(-18f * dt));

		QueueRedraw();
	}

	/// <summary>Angle de dispersion (degrés) → pixels de référence (1080 de haut), avec le champ de vision actuel de la caméra.</summary>
	private float SpreadPixels(float degrees)
	{
		var cam = GetViewport()?.GetCamera3D();
		float fov = cam?.Fov ?? 75f;
		float pxPerTan = 540f / Mathf.Tan(Mathf.DegToRad(fov) * 0.5f);
		return Mathf.Tan(Mathf.DegToRad(degrees)) * pxPerTan;
	}

	private static WeaponManager FindWeapons(Node root)
	{
		if (root == null) return null;
		foreach (var child in root.GetChildren())
		{
			if (child is WeaponManager w) return w;
			if (FindWeapons(child) is { } found) return found;
		}
		return null;
	}

	// ------------------------------------------------------------------ dessin

	public override void _Draw()
	{
		float s = Size.Y / 1080f;                // tout est pensé pour un écran de 1080 de haut
		var c = Size / 2f;
		float hip = 1f - _opticBlend;

		if (hip > 0.01f)
		{
			float a = hip;
			switch (_shape)
			{
				case Shape.Dot: DrawDot(c, 2.2f * s, a); break;
				case Shape.Cross: DrawCross(c, _gap * s, s, a); break;
				case Shape.Ring: DrawRing(c, Mathf.Max(14f, _gap * 1.1f) * s, s, a); break;
				case Shape.Shotgun: DrawShotgun(c, _gap * s, s, a); break;
			}
		}
		if (_opticBlend > 0.01f) DrawOptic(c, s, _opticBlend);
		if (GrappleIndicator != 0)
		{
			var col = GrappleIndicator == 2 ? GrappleInRange : GrappleOutOfRange;
			DrawArc(c, 26f * s, 0f, Mathf.Tau, 48, Fade(Outline, col.A * 0.6f), 4f * s, true);
			DrawArc(c, 26f * s, 0f, Mathf.Tau, 48, col, 2f * s, true);
		}
	}

	/// <summary>Trait clair cerné de noir.</summary>
	private void Stroke(Vector2 a, Vector2 b, float width, float alpha)
	{
		DrawLine(a, b, Fade(Outline, alpha), width + 2f, true);
		DrawLine(a, b, Fade(Light, alpha), width, true);
	}

	private void DrawDot(Vector2 c, float r, float alpha)
	{
		DrawCircle(c, r + 1f, Fade(Outline, alpha));
		DrawCircle(c, r, Fade(Light, alpha));
	}

	private void DrawCross(Vector2 c, float gap, float s, float alpha)
	{
		float len = 10f * s, w = 2.4f * s;
		foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
			Stroke(c + d * gap, c + d * (gap + len), w, alpha);
		DrawDot(c, 1.2f * s, alpha);
	}

	/// <summary>Visée aux organes de visée : un rond, quatre petites marques et un point (comme un viseur fixe).</summary>
	private void DrawRing(Vector2 c, float r, float s, float alpha)
	{
		float w = 2f * s;
		DrawArc(c, r, 0f, Mathf.Tau, 48, Fade(Outline, alpha), w + 2f, true);
		DrawArc(c, r, 0f, Mathf.Tau, 48, Fade(Light, alpha), w, true);
		foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
			Stroke(c + d * (r + 2f * s), c + d * (r + 6f * s), w, alpha);
		DrawDot(c, 1.6f * s, alpha);
	}

	/// <summary>Fusil à pompe : quatre coins arrondis qui encadrent la gerbe des plombs.</summary>
	private void DrawShotgun(Vector2 c, float half, float s, float alpha)
	{
		float w = 2f * s, radius = Mathf.Min(7f * s, half * 0.45f), leg = Mathf.Max(4f * s, half * 0.35f);
		for (int i = 0; i < 4; i++)
		{
			float sx = i == 0 || i == 3 ? -1f : 1f, sy = i < 2 ? -1f : 1f;
			var corner = c + new Vector2(sx, sy) * half;
			var arcCenter = corner - new Vector2(sx, sy) * radius;
			float start = Mathf.Atan2(sy, 0f), end = Mathf.Atan2(0f, sx);
			// arc du coin (du bord horizontal au bord vertical), puis une branche de chaque côté
			var pts = new Vector2[10];
			for (int k = 0; k < pts.Length; k++)
			{
				float t = k / (float)(pts.Length - 1);
				float ang = Mathf.LerpAngle(start, end, t);
				pts[k] = arcCenter + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
			}
			var hEnd = new Vector2(arcCenter.X - sx * leg, corner.Y);
			var vEnd = new Vector2(corner.X, arcCenter.Y - sy * leg);
			var line = new Vector2[pts.Length + 2];
			line[0] = hEnd;
			Array.Copy(pts, 0, line, 1, pts.Length);
			line[^1] = vEnd;
			DrawPolyline(line, Fade(Outline, alpha), w + 2f, true);
			DrawPolyline(line, Fade(Light, alpha), w, true);
		}
		DrawDot(c, 1.4f * s, alpha);
	}

	// ------------------------------------------------------------------ lunettes

	private void DrawOptic(Vector2 c, float s, float alpha)
	{
		switch (_opticId)
		{
			case "optic_reddot":
				return;      // le viseur point rouge garde son propre point
			case "optic_2x":
				DrawArrow(c, s, alpha);
				return;
			case "optic_4x":
				DrawFineCross(c, s, alpha);
				return;
			case "optic_6x":
				DrawTarget(c, s, alpha);
				return;
			default:      // holographique 1x et lunettes futures sans réticule dédié
				DrawHolo(c, s, alpha);
				return;
		}
	}

	/// <summary>Holographique x2 : une petite flèche verte dont la pointe est le point visé.</summary>
	private void DrawArrow(Vector2 c, float s, float alpha)
	{
		float w = 3f * s, wing = 11f * s, drop = 9f * s;
		var tip = c;
		var left = new[] { c + new Vector2(-wing, drop), tip, c + new Vector2(wing, drop) };
		DrawPolyline(left, Fade(Outline, alpha * 0.7f), w + 2f, true);
		DrawPolyline(left, Fade(Arrow, alpha), w, true);
		// tige courte sous la flèche, avec un écart : l'œil se pose sur la pointe
		var a = c + new Vector2(0, drop + 6f * s); var b = c + new Vector2(0, drop + 16f * s);
		DrawLine(a, b, Fade(Outline, alpha * 0.7f), w + 2f, true);
		DrawLine(a, b, Fade(Arrow, alpha), w, true);
	}

	/// <summary>Holographique 1x : anneau et point rouges.</summary>
	private void DrawHolo(Vector2 c, float s, float alpha)
	{
		DrawArc(c, 22f * s, 0f, Mathf.Tau, 64, Fade(HoloRed, alpha * 0.9f), 1.6f * s, true);
		DrawCircle(c, 1.8f * s, Fade(HoloRed, alpha));
	}

	/// <summary>Lunette x4 : croix fine sombre avec un point central.</summary>
	private void DrawFineCross(Vector2 c, float s, float alpha)
	{
		float len = 60f * s, gap = 6f * s, w = 1.4f * s;
		foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
		{
			DrawLine(c + d * gap, c + d * len, Fade(ScopeHalo, alpha), w + 2f, true);
			DrawLine(c + d * gap, c + d * len, Fade(ScopeInk, alpha), w, true);
		}
		DrawCircle(c, 1.6f * s, Fade(ScopeInk, alpha));
	}

	/// <summary>Lunette x6 : vraie cible de tireur — gros piquets sur les bords, croix fine au centre graduée de points, point central.</summary>
	private void DrawTarget(Vector2 c, float s, float alpha)
	{
		float reach = 260f * s;          // jusqu'au bord du champ de la lunette
		float inner = 110f * s;          // fin des gros piquets, début de la croix fine
		float thin = 1.2f * s, thick = 5f * s;
		var ink = Fade(ScopeInk, alpha);
		var halo = Fade(ScopeHalo, alpha);
		foreach (var d in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
		{
			// piquets épais (pas de piquet en haut : le haut de la cible reste dégagé, comme sur les lunettes de tir)
			if (d != Vector2.Up)
			{
				DrawLine(c + d * inner, c + d * reach, halo, thick + 2f, true);
				DrawLine(c + d * inner, c + d * reach, ink, thick, true);
			}
			// croix fine
			DrawLine(c + d * 3f * s, c + d * (d == Vector2.Up ? reach : inner), halo, thin + 2f, true);
			DrawLine(c + d * 3f * s, c + d * (d == Vector2.Up ? reach : inner), ink, thin, true);
			// graduations (points), tous les 22 px
			for (int i = 1; i <= 4; i++)
			{
				var p = c + d * (22f * s * i);
				DrawCircle(p, 2.3f * s, halo);
				DrawCircle(p, 1.7f * s, ink);
			}
		}
		// petites marques de correction de chute sous le centre
		for (int i = 1; i <= 3; i++)
		{
			float y = 22f * s * i, half = (8f - i) * s;
			DrawLine(c + new Vector2(-half, y), c + new Vector2(half, y), ink, thin, true);
		}
		DrawCircle(c, 1.5f * s, ink);
	}

	private static Color Fade(Color color, float alpha) => new Color(color.R, color.G, color.B, color.A * alpha);
}
