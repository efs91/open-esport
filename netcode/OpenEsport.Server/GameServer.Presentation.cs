using System;
using System.Linq;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	public sealed partial class GameServer
	{
		/// <summary>Équipe championne de la présentation (255 = aucune) et son meilleur joueur (0xFFFF = aucun).</summary>
		private byte _championTeam = 255;
		private ushort _championPlayer = 0xFFFF;
		/// <summary>Temps restant de la présentation à partir duquel on montre l'équipe championne (0 = jamais).</summary>
		private float _championLeft;

		/// <summary>
		/// Équipes faites (après la salle d'attente, ou le choix des légendes) : les cartes joueur de son équipe pendant <see cref="ServerOptions.TeamCardsSeconds"/>,
		/// puis l'équipe championne (celle du joueur au meilleur dernier résultat) pendant <see cref="ServerOptions.ChampionSeconds"/> ; ensuite la partie démarre.
		/// Sans présentation réglée : départ immédiat.
		/// </summary>
		private void BeginPresentation()
		{
			_championTeam = 255; _championPlayer = 0xFFFF; _championLeft = 0f;
			if (_opt.TeamCardsSeconds <= 0f && _opt.ChampionSeconds <= 0f) { StartMatch(); return; }
			FillBots();
			if (_opt.ChampionSeconds > 0f && Champions.Pick(_players.Select(p => (p, p.Team, p.Last)), out var best, out byte team))
			{
				_championTeam = team; _championPlayer = best.Id; _championLeft = _opt.ChampionSeconds;
				Log($"Équipe championne : {team} ({best.Name}, dernier résultat : {(best.Last.Won ? "victoire" : $"{best.Last.Placement}e")}, {best.Last.Kills} élimination(s))");
			}
			Phase = MatchPhase.Presenting;
			_countdown = Math.Max(0f, _opt.TeamCardsSeconds) + _championLeft;
			if (_countdown <= 0f) { StartMatch(); return; }
			BroadcastRoster();
			SendStatusToAll();
		}

		private void TickPresentation(float dt)
		{
			bool before = _countdown > _championLeft;
			_countdown -= dt;
			if (before && _countdown <= _championLeft && _championLeft > 0f) SendStatusToAll();      // au tour de l'équipe championne
			if (_countdown > 0f) return;
			_countdown = -1f;
			StartMatch();
		}
	}
}
