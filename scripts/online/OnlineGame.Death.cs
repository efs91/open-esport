using System.Linq;
using Godot;
using OpenEsport.Core;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Battle royale : écran de mort (suivre la partie, récapitulatif de mort, résumé du match) et fin de partie.
	/// Mort, on peut regarder un coéquipier : le serveur place le joueur mort sur lui (on reçoit ce qui l'entoure) et la caméra se met derrière lui.
	/// </summary>
	public partial class OnlineGame
	{
		private DeathScreen _death;
		private bool _deathOver;
		private Vector3? _camHome;

		/// <summary>À chaque image : ouvre, met à jour ou ferme l'écran de mort. Vrai s'il est ouvert (il remplace l'écran de fin).</summary>
		private bool UpdateDeathScreen(MatchStatus m, bool royale, bool modal)
		{
			bool over = m.Phase == MatchPhase.Over;
			bool show = royale && !modal && !Spectating && ((!Client.Alive && m.Phase == MatchPhase.Playing && DeathCamDone) || over);      // d'abord la chute du personnage
			bool open = _death != null && GodotObject.IsInstanceValid(_death);
			if (!show)
			{
				if (open)
				{
					_death.QueueFree(); _death = null;
					// réanimé à une balise : on reprend la main
					if (Client.Alive && m.Phase == MatchPhase.Playing) Input.MouseMode = Input.MouseModeEnum.Captured;
				}
				RestoreWatchCamera();
				return false;
			}
			if (!open)
			{
				_death = new DeathScreen { Name = "EcranMort", OnLeave = LeaveToMenu, OnNextWatch = () => Client.Watch(0xFFFF) };
				AddChild(_death);
				_death.Select(over ? DeathScreen.Tab.Summary : DeathScreen.Tab.Recap);
				_deathOver = over;
			}
			if (over && !_deathOver) { _deathOver = true; _death.Select(DeathScreen.Tab.Summary); }      // la partie se termine pendant qu'on regarde

			if (over && m.Placement == 1) _death.SetTitle(I18n.T("VICTOIRE !"), new Color(1f, 0.85f, 0.25f));
			else if (over) _death.SetTitle(I18n.T("PARTIE TERMINÉE — #{0}", Mathf.Max(2, (int)m.Placement)), Colors.White);
			else _death.SetTitle(m.Placement > 0 ? I18n.T("ÉQUIPE ÉLIMINÉE — #{0}", m.Placement) : I18n.T("ÉLIMINÉ — ton équipe est toujours en jeu"), new Color(1f, 0.4f, 0.35f));
			_death.SetWatchAvailable(!Client.Alive && !over && m.PlayersAlive > 0);
			bool legends = Client.Roster.Any(r => r.Legend != 0);
			_death.ShowRecap(Client.Recap, Client.Roster, Client.PlayerId, legends);
			_death.ShowSummary(Client.Summary, Client.Roster, legends);
			if (Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible;
			return true;
		}

		/// <summary>
		/// Onglet « Suivre la partie » : vue à la première personne du joueur regardé (celui sur qui le serveur m'a placé) :
		/// la caméra est à ses yeux, tournée comme lui, et son corps est caché.
		/// </summary>
		private void DeathWatchCamera(float delta)
		{
			bool watching = _death != null && GodotObject.IsInstanceValid(_death) && _death.Current == DeathScreen.Tab.Watch && !Client.Alive;
			if (!watching) { RestoreWatchCamera(); return; }
			var cam = _head.GetNodeOrNull<Camera3D>("Camera");
			if (cam == null) return;
			_camHome ??= cam.Position;
			var me = Client.Predicted.Pos;
			InterpolatedEntity target = default;
			float best = 12f;
			bool found = false;
			foreach (var e in _seen)
			{
				if (e.Kind != EntityKind.Player || e.Id == Client.PlayerId || e.Has(EntityFlags.Dead)) continue;
				float d = Vec3.Distance(e.Pos, me);
				if (d < best) { best = d; target = e; found = true; }
			}
			if (!found) return;
			if (_watchedId != target.Id) { HideWatched(false); _watchedId = target.Id; }
			HideWatched(true);
			_death.SetWatching(NameOf(target.Id));
			_weapons.HideViewmodels = true;
			float eye = target.Has(EntityFlags.Sliding) ? Sim.EyeSliding : (target.Has(EntityFlags.Crouching) ? Sim.EyeCrouching : Sim.EyeStanding);
			_player.GlobalPosition = new Vector3(target.Pos.X, target.Pos.Y + _player.ColliderHeight * 0.5f, target.Pos.Z);
			_head.Position = new Vector3(_head.Position.X, target.Pos.Y + eye - _player.GlobalPosition.Y, _head.Position.Z);
			_player.GlobalRotation = new Vector3(0f, target.Yaw, 0f);
			_head.Rotation = new Vector3(target.Pitch, _head.Rotation.Y, _head.Rotation.Z);
			cam.Position = Vector3.Zero;
		}

		private ushort _watchedId = 0xFFFF;

		private void HideWatched(bool hidden)
		{
			if (_watchedId != 0xFFFF && _remotes.TryGetValue(_watchedId, out var r) && GodotObject.IsInstanceValid(r)) r.ViewedFromInside = hidden;
		}

		private void RestoreWatchCamera()
		{
			HideWatched(false);
			_watchedId = 0xFFFF;
			if (_camHome == null) return;
			var cam = _head?.GetNodeOrNull<Camera3D>("Camera");
			if (cam != null) cam.Position = _camHome.Value;
			_camHome = null;
		}
	}
}
