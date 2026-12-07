using Godot;
using OpenEsport.Core;

namespace Openesport.Online
{
	/// <summary>
	/// Mort du joueur : son personnage tombe en arrière (animation « Dying Backwards »), vu à la troisième personne, là où il a été tué.
	/// Plus d'arme en main, plus de HUD, plus de tir ni de déplacement. En battle royale, l'écran de mort arrive après la chute.
	/// </summary>
	public partial class OnlineGame
	{
		/// <summary>Durée de la vue de la chute avant l'écran de mort (battle royale).</summary>
		private const double DeathCamSeconds = 2.6;
		/// <summary>Recul de la caméra derrière le corps (m).</summary>
		private const float DeathCamBack = 3.4f;
		private double _deadSince = -1;
		private RemotePlayer _deathBody;

		/// <summary>La chute est finie : l'écran de mort peut s'ouvrir.</summary>
		private bool DeathCamDone => _deadSince >= 0 && Time.GetTicksMsec() / 1000.0 - _deadSince >= DeathCamSeconds;

		/// <summary>Mort pendant la partie (ou au lobby, où l'on se bat aussi) : ni observateur, ni avant d'avoir joué.</summary>
		private bool DeadInPlay(MatchStatus m)
			=> !Client.Alive && !Spectating && Client.MatchKnown
			   && (m.Phase == MatchPhase.Playing || (m.Phase == MatchPhase.Lobby && _mapName == Maps.Lobby.Key));

		/// <summary>À chaque image : vue de la mort. Vrai tant que la caméra regarde son propre corps tomber.</summary>
		private bool UpdateDeathView(Vec3 view, MatchStatus m)
		{
			bool dead = DeadInPlay(m);
			_hud.SetHudHidden(dead);
			if (_modeHud != null && GodotObject.IsInstanceValid(_modeHud)) _modeHud.Visible = !dead;
			if (!dead) { _deadSince = -1; FreeDeathBody(); return false; }
			if (_deadSince < 0)
			{
				_deadSince = Time.GetTicksMsec() / 1000.0;
				SoundBank.Play(this, "mort", null, 0f, 0f);
				FreeDeathBody();
				_deathBody = new RemotePlayer { Id = 0xFFFD, Name = "CorpsMort" };
				_worldRoot.AddChild(_deathBody);
				_deathBody.SetLegend(Client.Predicted.Legend);
				_deathBody.SetLook(CharacterAppearance.Current.Pack());
				_deathBody.ShowDeath(new Vector3(view.X, view.Y, view.Z), _player.GlobalRotation.Y);
			}
			// « suivre la partie » (battle royale) : la caméra passe chez un coéquipier
			bool watching = _death != null && GodotObject.IsInstanceValid(_death) && _death.Current == DeathScreen.Tab.Watch;
			if (watching) { FreeDeathBody(); return false; }
			return _deathBody != null && GodotObject.IsInstanceValid(_deathBody);
		}

		private void FreeDeathBody()
		{
			if (_deathBody != null && GodotObject.IsInstanceValid(_deathBody)) _deathBody.QueueFree();
			_deathBody = null;
		}
	}
}
