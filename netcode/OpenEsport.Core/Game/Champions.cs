using System;
using System.Collections.Generic;

namespace OpenEsport.Core
{
	/// <summary>Dernier résultat enregistré d'un joueur (sa dernière partie, quel que soit son âge ou son mode).</summary>
	public sealed class LastResult
	{
		public bool Won;
		/// <summary>Place de son équipe (0 = inconnue) parmi <see cref="Players"/> joueurs.</summary>
		public int Placement, Players, Kills;
		public long Damage;
		/// <summary>Date de la partie (secondes Unix).</summary>
		public long At;

		/// <summary>Part des joueurs battus (1 = premier, 0 = dernier ou inconnu).</summary>
		public double Standing => Won ? 1.0 : Placement <= 0 || Players <= 1 ? 0.0 : Math.Clamp((Players - Placement) / (double)(Players - 1), 0.0, 1.0);

		/// <summary>
		/// Meilleur des deux : la victoire d'abord, puis la place (relative au nombre de joueurs), puis les éliminations, puis les dégâts, puis la plus récente.
		/// Positif si <paramref name="a"/> est meilleur.
		/// </summary>
		public static int Compare(LastResult a, LastResult b)
		{
			if (a == null || b == null) return a == null ? (b == null ? 0 : -1) : 1;
			if (a.Won != b.Won) return a.Won ? 1 : -1;
			int c = a.Standing.CompareTo(b.Standing);
			if (c != 0) return c;
			if (a.Kills != b.Kills) return a.Kills.CompareTo(b.Kills);
			if (a.Damage != b.Damage) return a.Damage.CompareTo(b.Damage);
			return a.At.CompareTo(b.At);
		}
	}

	/// <summary>
	/// Équipe championne présentée avant le départ : celle du joueur dont le dernier résultat est le meilleur
	/// (une équipe complète qui a joué ensemble a le même résultat : c'est donc aussi la meilleure équipe de la partie précédente). En solo, ce joueur.
	/// </summary>
	public static class Champions
	{
		/// <summary>Le meilleur joueur (son identifiant et son équipe) parmi ceux qui ont un dernier résultat ; faux si aucun n'en a.</summary>
		public static bool Pick<T>(IEnumerable<(T id, byte team, LastResult last)> players, out T best, out byte team)
		{
			best = default; team = 0;
			LastResult top = null;
			foreach (var (id, t, last) in players)
			{
				if (last == null || LastResult.Compare(last, top) <= 0) continue;
				top = last; best = id; team = t;
			}
			return top != null;
		}
	}
}
