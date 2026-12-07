using System.Collections.Generic;
using System.Linq;
using Godot;
using OpenEsport.Core;
using Openesport.Utils;

namespace Openesport.Online
{
	/// <summary>
	/// Battle royale en équipe : cartes de réanimation et balises. La carte d'un coéquipier éliminé se ramasse avec la touche d'action
	/// (elle ne va pas dans l'inventaire) ; près d'une balise, maintenir la touche fait revenir les coéquipiers dont on porte la carte.
	/// Les cartes de mes coéquipiers au sol et les balises sont sur la mini-carte et la grande carte.
	/// </summary>
	public partial class OnlineGame
	{
		private RespawnView _respawnView;
		private readonly List<Vector3> _cardMarks = new(), _beaconMarks = new();
		private readonly List<bool> _beaconActive = new();

		private void SetupRespawn(Node worldRoot, StaticWorld world)
		{
			_respawnView = new RespawnView { Name = "Reanimation", Visible = false };
			worldRoot.AddChild(_respawnView);
			_respawnView.Build(world.Data);
			Client.RespawnChanged += () => _respawnView.Apply(Client.Respawn, MyTeam, NameOf);
		}

		/// <summary>On réanime à une balise dans cette partie : battle royale en équipe.</summary>
		private bool RespawnRules => Client.MatchKnown && !Client.ModeKnown && Client.TeamSize > 1;      // battle royale : le serveur n'envoie pas d'état de mode

		/// <summary>Balise à portée de ma position (-1 aucune).</summary>
		private int BeaconInReach()
		{
			var me = Client.Predicted.Pos;
			var list = _respawnView.Beacons;
			for (int i = 0; i < list.Count; i++)
			{
				float dx = list[i].X - me.X, dz = list[i].Z - me.Z;
				if (dx * dx + dz * dz <= RespawnState.BeaconReach * RespawnState.BeaconReach && Mathf.Abs(list[i].Y - me.Y) < 3f) return i;
			}
			return -1;
		}

		/// <summary>À chaque image : visibilité, marques des cartes, cartes portées ; retourne la consigne à afficher (ou null).</summary>
		private string UpdateRespawn()
		{
			if (_respawnView == null) return null;
			bool on = RespawnRules;
			_respawnView.Visible = on;
			_cardMarks.Clear(); _beaconMarks.Clear(); _beaconActive.Clear();
			if (!on) { _hud.SetRespawn(_cardMarks, _beaconMarks, _beaconActive); _hud.SetCarriedCards(""); return null; }
			var state = Client.Respawn;
			byte team = MyTeam;
			var carried = new List<string>();
			string pick = null;
			var me = Client.Predicted.Pos;
			foreach (var c in state.Cards)
			{
				if (c.Team != team) continue;
				if (c.OnGround) _cardMarks.Add(new Vector3(c.Pos.X, c.Pos.Y, c.Pos.Z));
				if (c.Carrier == Client.PlayerId) carried.Add(NameOf(c.Owner));
				if (c.OnGround && c.Owner != Client.PlayerId && Client.Alive && pick == null)
				{
					float dx = c.Pos.X - me.X, dz = c.Pos.Z - me.Z;
					if (dx * dx + dz * dz <= RespawnState.CardReach * RespawnState.CardReach && Mathf.Abs(c.Pos.Y - me.Y) < 2.5f) pick = NameOf(c.Owner);
				}
			}
			for (int i = 0; i < _respawnView.Beacons.Count; i++) { _beaconMarks.Add(_respawnView.Beacons[i]); _beaconActive.Add(_respawnView.IsActive(i)); }
			_hud.SetRespawn(_cardMarks, _beaconMarks, _beaconActive);
			_hud.SetCarriedCards(carried.Count == 0 ? "" : I18n.T("Cartes de réanimation : {0}   —   va à une balise", string.Join(", ", carried)));
			if (!Client.Alive) return null;
			if (carried.Count > 0 && BeaconInReach() >= 0 && Client.Match.CanRevive)
				return Client.Match.Revive > 0 ? I18n.T("Réanimation à la balise… ({0})", string.Join(", ", carried)) : I18n.T("Maintenir {1} : réanimer {0}", string.Join(", ", carried), GameSettings.KeyOf(InputManager.Actions.INTERACT));
			if (pick != null) return I18n.T("{1} : ramasser la carte de réanimation de {0}", pick, GameSettings.KeyOf(InputManager.Actions.INTERACT));
			return null;
		}
	}
}
