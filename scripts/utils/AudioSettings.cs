using System;
using Godot;

namespace Openesport.Utils
{
	/// <summary>
	/// Volumes du jeu (menu Paramètres → Son) : général, musique et effets sonores, enregistrés dans user://audio.cfg.
	/// Deux bus sont ajoutés au démarrage sous « Master » : « Musique » et « Effets ». Tout lecteur de son qui apparaît sur « Master »
	/// (armes, pas, ambiance, interface…) passe sur « Effets » ; une musique se joue sur le bus <see cref="MusicBus"/>.
	/// </summary>
	public static class AudioSettings
	{
		public const string MusicBus = "Musique", EffectsBus = "Effets";
		private const string Path = "user://audio.cfg";

		/// <summary>Volumes de 0 à 1 (1 = volume d'origine).</summary>
		public static float Master { get; private set; } = 1f;
		public static float Music { get; private set; } = 0.8f;
		public static float Effects { get; private set; } = 1f;

		private static bool _installed;

		public static void Install(SceneTree tree)
		{
			if (_installed) return;
			_installed = true;
			EnsureBus(MusicBus);
			EnsureBus(EffectsBus);
			var cfg = new ConfigFile();
			if (cfg.Load(Path) == Error.Ok)
			{
				Master = Mathf.Clamp((float)cfg.GetValue("volume", "master", Master), 0f, 1f);
				Music = Mathf.Clamp((float)cfg.GetValue("volume", "music", Music), 0f, 1f);
				Effects = Mathf.Clamp((float)cfg.GetValue("volume", "effects", Effects), 0f, 1f);
			}
			ApplyAll();
			tree.NodeAdded += Route;
			foreach (var n in tree.Root.FindChildren("*", "", true, false)) Route(n);       // ce qui existe déjà
		}

		public static void SetMaster(float v) { Master = Mathf.Clamp(v, 0f, 1f); ApplyAll(); }
		public static void SetMusic(float v) { Music = Mathf.Clamp(v, 0f, 1f); ApplyAll(); }
		public static void SetEffects(float v) { Effects = Mathf.Clamp(v, 0f, 1f); ApplyAll(); }

		public static void Save()
		{
			var cfg = new ConfigFile();
			cfg.SetValue("volume", "master", Master);
			cfg.SetValue("volume", "music", Music);
			cfg.SetValue("volume", "effects", Effects);
			if (cfg.Save(Path) != Error.Ok) GD.PrintErr("[AudioSettings] écriture impossible : " + Path);
		}

		private static void ApplyAll()
		{
			Apply(0, Master);
			Apply(AudioServer.GetBusIndex(MusicBus), Music);
			Apply(AudioServer.GetBusIndex(EffectsBus), Effects);
		}

		private static void Apply(int bus, float linear)
		{
			if (bus < 0) return;
			AudioServer.SetBusMute(bus, linear <= 0.001f);
			AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Math.Max(linear, 0.001f)));
		}

		private static void EnsureBus(string name)
		{
			if (AudioServer.GetBusIndex(name) >= 0) return;
			int i = AudioServer.BusCount;
			AudioServer.AddBus(i);
			AudioServer.SetBusName(i, name);
			AudioServer.SetBusSend(i, "Master");
		}

		/// <summary>Un son posé sur « Master » est un effet : il passe sur le bus « Effets » (le volume général s'applique toujours).</summary>
		private static void Route(Node n)
		{
			switch (n)
			{
				case AudioStreamPlayer p when p.Bus == "Master": p.Bus = EffectsBus; break;
				case AudioStreamPlayer2D p when p.Bus == "Master": p.Bus = EffectsBus; break;
				case AudioStreamPlayer3D p when p.Bus == "Master": p.Bus = EffectsBus; break;
			}
		}
	}
}
