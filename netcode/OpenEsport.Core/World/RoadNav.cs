using System;
using System.Collections.Generic;

namespace OpenEsport.Core
{
	/// <summary>
	/// Carte des routes des bots, calculée une fois au chargement de la carte : une grille grossière (cases de <see cref="Coarse"/> m)
	/// dont deux cases voisines sont reliées si l'on peut vraiment marcher de l'une à l'autre (navigation fine : pentes, relief interdit, obstacles).
	/// Un trajet court se cherche comme avant, case par case ; un long trajet (contourner une montagne pour rejoindre la zone) passe par cette carte,
	/// puis il est tiré au cordeau sur la grille fine : chaque tronçon se fait en ligne droite sans rien traverser.
	/// </summary>
	public sealed class RoadNav : INav
	{
		public const float Coarse = 5f;
		/// <summary>En deçà, on cherche d'abord le chemin case par case (plus précis près des obstacles).</summary>
		private const float ShortTrip = 70f;
		/// <summary>Limite de la recherche fine pour un trajet court (au-delà, la carte des routes prend le relais).</summary>
		private const int ShortExpansions = 6000;

		private readonly INav _fine;
		private readonly float _x0, _z0;
		private readonly int _w, _d;
		/// <summary>Point praticable représentant chaque case (NaN : case impraticable).</summary>
		private readonly Vec3[] _rep;
		private readonly bool[] _ok;
		/// <summary>Liaisons vers les 8 voisines (bit k : voisine k praticable et joignable).</summary>
		private readonly byte[] _links;

		private readonly float[] _g;
		private readonly int[] _stamp, _parent;
		private int _run;
		private readonly PriorityQueue<int, float> _open = new PriorityQueue<int, float>();
		private readonly List<Vec3> _pts = new List<Vec3>(256);

		private static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
		private static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

		public RoadNav(INav fine, WorldData data, Func<float, float, bool> walkable)
		{
			_fine = fine;
			_x0 = data.MinX; _z0 = data.MinZ;
			_w = Math.Max(1, (int)Math.Ceiling((data.MaxX - data.MinX) / Coarse));
			_d = Math.Max(1, (int)Math.Ceiling((data.MaxZ - data.MinZ) / Coarse));
			int n = _w * _d;
			_rep = new Vec3[n]; _ok = new bool[n]; _links = new byte[n];
			_g = new float[n]; _stamp = new int[n]; _parent = new int[n];
			// case praticable : au moins un tiers de ses points le sont ; son représentant est le point praticable le plus proche du centre
			for (int cz = 0; cz < _d; cz++)
				for (int cx = 0; cx < _w; cx++)
				{
					float x0 = _x0 + cx * Coarse, z0 = _z0 + cz * Coarse, mx = x0 + Coarse / 2f, mz = z0 + Coarse / 2f;
					int good = 0, total = 0; float best = float.MaxValue; Vec3 rep = default;
					for (float z = z0 + 0.5f; z < z0 + Coarse; z += 1f)
						for (float x = x0 + 0.5f; x < x0 + Coarse; x += 1f)
						{
							total++;
							if (!walkable(x, z)) continue;
							good++;
							float dd = (x - mx) * (x - mx) + (z - mz) * (z - mz);
							if (dd < best) { best = dd; rep = new Vec3(x, 0f, z); }
						}
					int i = cz * _w + cx;
					_ok[i] = good * 3 >= total;
					_rep[i] = rep;
				}
			// liaisons : on marche vraiment en ligne droite d'un représentant à l'autre
			for (int cz = 0; cz < _d; cz++)
				for (int cx = 0; cx < _w; cx++)
				{
					int i = cz * _w + cx;
					if (!_ok[i]) continue;
					for (int k = 0; k < 8; k++)
					{
						int nx = cx + DX[k], nz = cz + DZ[k];
						if (nx < 0 || nz < 0 || nx >= _w || nz >= _d) continue;
						int j = nz * _w + nx;
						if (!_ok[j]) continue;
						if (k < 4 ? j < i : false) { if ((_links[j] & (1 << Opposite(k))) != 0) _links[i] |= (byte)(1 << k); continue; }      // déjà testé dans l'autre sens
						if (_fine.LineClear(_rep[i], _rep[j])) _links[i] |= (byte)(1 << k);
					}
				}
		}

		private static int Opposite(int k) => k switch { 0 => 1, 1 => 0, 2 => 3, 3 => 2, 4 => 7, 5 => 6, 6 => 5, _ => 4 };

		public bool LineClear(Vec3 a, Vec3 b) => _fine.LineClear(a, b);
		public bool IsPortal(Vec3 waypoint) => _fine.IsPortal(waypoint);

		public bool FindPath(Vec3 from, Vec3 to, List<Vec3> path, int maxExpansions = 40000)
		{
			float dx = to.X - from.X, dz = to.Z - from.Z;
			bool shortTrip = dx * dx + dz * dz < ShortTrip * ShortTrip;
			if (shortTrip && _fine.FindPath(from, to, path, Math.Min(maxExpansions, ShortExpansions))) return true;
			// long trajet : la carte des routes seulement (une recherche fine sur toute la carte échouerait de toute façon, après un long calcul)
			if (Roads(from, to, path)) return true;
			return !shortTrip ? false : _fine.FindPath(from, to, path, Math.Min(maxExpansions, ShortExpansions));
		}

		private int Cell(float x, float z)
		{
			int cx = (int)Math.Floor((x - _x0) / Coarse), cz = (int)Math.Floor((z - _z0) / Coarse);
			if (cx < 0 || cz < 0 || cx >= _w || cz >= _d) return -1;
			return cz * _w + cx;
		}

		/// <summary>Case praticable la plus proche (jusqu'à 4 cases), joignable en ligne droite depuis la position si possible.</summary>
		private int Snap(Vec3 p)
		{
			int c = Cell(p.X, p.Z);
			if (c >= 0 && _ok[c]) return c;
			int cx = (int)Math.Floor((p.X - _x0) / Coarse), cz = (int)Math.Floor((p.Z - _z0) / Coarse);
			int best = -1; float bd = float.MaxValue;
			for (int r = 1; r <= 4 && best < 0; r++)
				for (int oz = -r; oz <= r; oz++)
					for (int ox = -r; ox <= r; ox++)
					{
						if (Math.Max(Math.Abs(ox), Math.Abs(oz)) != r) continue;
						int nx = cx + ox, nz = cz + oz;
						if (nx < 0 || nz < 0 || nx >= _w || nz >= _d) continue;
						int i = nz * _w + nx;
						if (!_ok[i]) continue;
						float d = Vec3.DistanceSquared(new Vec3(p.X, 0, p.Z), _rep[i]) + (_fine.LineClear(p, _rep[i]) ? 0f : 400f);
						if (d < bd) { bd = d; best = i; }
					}
			return best;
		}

		private bool Roads(Vec3 from, Vec3 to, List<Vec3> path)
		{
			path.Clear();
			int start = Snap(from), goal = Snap(to);
			if (start < 0 || goal < 0) return false;
			int gx = goal % _w, gz = goal / _w;
			_run++;
			_open.Clear();
			_g[start] = 0f; _stamp[start] = _run; _parent[start] = -1;
			_open.Enqueue(start, 0f);
			// but injoignable (autre îlot, au milieu d'un relief) : on va à la case atteinte la plus proche du but, jamais tout droit vers lui
			int closest = start; float closestH = float.MaxValue;
			while (_open.TryDequeue(out int cur, out _))
			{
				if (cur == goal) { closest = goal; break; }
				int cx = cur % _w, cz = cur / _w;
				float ch = (cx - gx) * (cx - gx) + (cz - gz) * (cz - gz);
				if (ch < closestH) { closestH = ch; closest = cur; }
				byte links = _links[cur];
				for (int k = 0; k < 8; k++)
				{
					if ((links & (1 << k)) == 0) continue;
					int ni = (cz + DZ[k]) * _w + cx + DX[k];
					float ng = _g[cur] + (k < 4 ? 1f : 1.4142f);
					if (_stamp[ni] == _run && ng >= _g[ni]) continue;
					_stamp[ni] = _run; _g[ni] = ng; _parent[ni] = cur;
					float hx = Math.Abs(cx + DX[k] - gx), hz = Math.Abs(cz + DZ[k] - gz);
					_open.Enqueue(ni, ng + (hx + hz) + (1.4142f - 2f) * Math.Min(hx, hz));
				}
			}
			if (closest == start && start != goal) return false;
			_pts.Clear();
			for (int c = closest; c >= 0; c = _parent[c]) _pts.Add(_rep[c]);
			_pts.Add(new Vec3(from.X, 0f, from.Z));
			_pts.Reverse();
			if (closest == goal) _pts.Add(new Vec3(to.X, 0f, to.Z));
			// tirer au cordeau sur la grille fine : on garde le point le plus lointain encore joignable en ligne droite
			int i = 0;
			while (i < _pts.Count - 1)
			{
				// du plus loin au plus près, en divisant l'écart par deux : peu de tests même sur un long chemin
				int j = Math.Min(_pts.Count - 1, i + 32);
				while (j > i + 1 && !_fine.LineClear(_pts[i], _pts[j])) j = i + (j - i) / 2;
				path.Add(_pts[j]);
				i = j;
			}
			return path.Count > 0;
		}
	}
}
