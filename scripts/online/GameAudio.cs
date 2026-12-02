using Godot;

namespace Openesport.Online
{
	/// <summary>Sons du jeu en ligne : pas, sauts, atterrissages et coups de feu des autres joueurs, tous positionnés dans l'espace (3D).</summary>
	public static class GameAudio
	{
		private const string StepDir = "res://assets/sounds/foosteps/conctrete/";
		private static AudioStream[] _jog, _jump, _land;
		private static AudioStreamWav _shot, _shotLight, _boom, _bang, _ping, _teleport, _pickup;

		private static AudioStream[] Load(string prefix, int count)
		{
			var list = new System.Collections.Generic.List<AudioStream>();
			for (int i = 1; i <= count; i++)
			{
				var s = GD.Load<AudioStream>($"{StepDir}{prefix}{i}.WAV");
				if (s != null) list.Add(s);
			}
			return list.ToArray();
		}

		private static void Init()
		{
			if (_jog != null) return;
			using var _trace = Openesport.Diagnostics.LagTracer.Scope("GameAudio.Init (chargement des sons)");
			_jog = Load("Footstep_Concrete_Boots_Jog_", 8);
			_jump = Load("Footstep_Concrete_Boots_Jump_", 4);
			_land = Load("Footstep_Concrete_Boots_Land_", 4);
			_shot = Synthesize(0.42f, 70f, 16f, 1f);
			_shotLight = Synthesize(0.28f, 130f, 24f, 0.8f);
			_boom = Synthesize(1.3f, 48f, 4f, 1.3f);
			_bang = Synthesize(0.5f, 260f, 14f, 1.0f);
			_ping = Synthesize(0.18f, 1100f, 20f, 0.35f);
			_teleport = Sweep(0.55f, 180f, 1400f, 0.5f, 0.45f);
			_pickup = Sweep(0.22f, 660f, 990f, 0.05f, 0.4f);
		}

		/// <summary>Glissando synthétisé (téléporteur, ramassage d'arène) : sinus de <paramref name="fromHz"/> à <paramref name="toHz"/>, un peu de souffle, attaque douce.</summary>
		private static AudioStreamWav Sweep(float seconds, float fromHz, float toHz, float noiseAmount, float gain)
		{
			const int rate = 32000;
			int n = (int)(seconds * rate);
			var data = new byte[n * 2];
			var rng = new System.Random(9);
			float phase = 0f, lp = 0f;
			for (int i = 0; i < n; i++)
			{
				float t = i / (float)rate, k = t / seconds;
				float hz = fromHz + (toHz - fromHz) * k * k;
				phase += Mathf.Tau * hz / rate;
				lp += ((float)(rng.NextDouble() * 2 - 1) - lp) * 0.2f;
				float env = Mathf.Min(1f, t * 40f) * Mathf.Pow(1f - k, 1.6f);
				float v = Mathf.Clamp((Mathf.Sin(phase) * 0.8f + Mathf.Sin(phase * 2.01f) * 0.25f + lp * noiseAmount) * env * gain, -1f, 1f);
				short s16 = (short)(v * 32000);
				data[i * 2] = (byte)(s16 & 0xFF);
				data[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
			}
			return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false };
		}

		/// <summary>Coup de feu synthétisé : claquement (bruit) + grondement grave qui s'éteint.</summary>
		private static AudioStreamWav Synthesize(float seconds, float thumpHz, float decay, float gain)
		{
			const int rate = 32000;
			int n = (int)(seconds * rate);
			var data = new byte[n * 2];
			var rng = new System.Random(5);
			float lp = 0f;
			for (int i = 0; i < n; i++)
			{
				float t = i / (float)rate;
				float noise = (float)(rng.NextDouble() * 2 - 1);
				lp += (noise - lp) * 0.35f;                       // bruit filtré : le « souffle »
				float crack = (noise - lp) * Mathf.Exp(-t * 90f); // front aigu très bref
				float body = lp * Mathf.Exp(-t * decay);
				float thump = Mathf.Sin(Mathf.Tau * thumpHz * t * (1f - 0.4f * t)) * Mathf.Exp(-t * decay * 0.8f);
				float v = Mathf.Clamp((crack * 0.9f + body * 1.1f + thump * 1.2f) * 0.6f * gain, -1f, 1f);
				short s16 = (short)(v * 32000);
				data[i * 2] = (byte)(s16 & 0xFF);
				data[i * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
			}
			return new AudioStreamWav { Data = data, Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Stereo = false };
		}

		private static readonly System.Random Rng = new System.Random();
		private static AudioStream Pick(AudioStream[] list) => list.Length == 0 ? null : list[Rng.Next(list.Length)];

		private static AudioStream _shieldBreak, _glassBreak;

		/// <summary>Charge un son en boucle (copie : le fichier importé reste tel quel).</summary>
		public static AudioStream Looping(string path)
		{
			var s = GD.Load<AudioStream>(path);
			if (s is AudioStreamMP3 mp3) { mp3 = (AudioStreamMP3)mp3.Duplicate(); mp3.Loop = true; return mp3; }
			if (s is AudioStreamOggVorbis ogg) { ogg = (AudioStreamOggVorbis)ogg.Duplicate(); ogg.Loop = true; return ogg; }
			return s;
		}

		/// <summary>Une vitre vole en éclats.</summary>
		public static void GlassBreak(Node parent, Vector3 pos)
		{
			_glassBreak ??= GD.Load<AudioStream>("res://assets/sounds/fenetre/kave_msri-glass-break-316720.mp3");
			PlayAt(parent, _glassBreak, pos, 0f, 70f, 8f, 0.95f + (float)Rng.NextDouble() * 0.1f);
		}

		/// <summary>Le bouclier d'un adversaire vient de casser sous nos tirs : son non spatialisé, pour le tireur.</summary>
		public static void ShieldBreak(Node parent)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
			_shieldBreak ??= GD.Load<AudioStream>("res://assets/sounds/shield/shield_break8.mp3");
			if (_shieldBreak == null) return;
			var p = new AudioStreamPlayer { Stream = _shieldBreak, VolumeDb = -2f, Bus = "Master" };
			parent.AddChild(p);
			p.Finished += p.QueueFree;
			p.Play();
		}

		/// <summary>Sons de la Capture du drapeau (annonces, non spatialisés).</summary>
		public enum FlagSound { PickedUp, Taken, Dropped, Returned, Captured }

		private static readonly System.Collections.Generic.Dictionary<FlagSound, AudioStream> _flagSounds = new();

		private static string FlagPath(FlagSound s) => "res://assets/sounds/capture_the_flag/" + s switch
		{
			FlagSound.PickedUp => "Flag picked up.mp3",      // notre équipe prend le drapeau adverse
			FlagSound.Taken => "flag taken.mp3",             // l'adversaire prend notre drapeau
			FlagSound.Dropped => "flag droped.mp3",
			FlagSound.Returned => "flag return.mp3",
			_ => "flag captured.mp3",
		};

		/// <summary>Annonce sonore de la Capture du drapeau, entendue partout (pas de position).</summary>
		public static void Flag(Node parent, FlagSound sound)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
			if (!_flagSounds.TryGetValue(sound, out var stream))
			{
				string path = FlagPath(sound);
				_flagSounds[sound] = stream = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
				if (stream == null) GD.PushWarning($"[GameAudio] son du drapeau introuvable : {path}");
			}
			if (stream == null) return;
			var p = new AudioStreamPlayer { Stream = stream, VolumeDb = -2f, Bus = "Master" };
			parent.AddChild(p);
			p.Finished += p.QueueFree;
			p.Play();
		}

		/// <summary>Joue un son 3D qui se supprime tout seul. maxDistance : au-delà, on n'entend plus rien.</summary>
		public static void PlayAt(Node parent, AudioStream stream, Vector3 position, float volumeDb, float maxDistance, float unitSize, float pitch = 1f)
		{
			if (stream == null || parent == null || !GodotObject.IsInstanceValid(parent)) return;
			var p = new AudioStreamPlayer3D
			{
				Stream = stream,
				VolumeDb = volumeDb,
				MaxDistance = maxDistance,
				UnitSize = unitSize,
				AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
				PitchScale = pitch,
				Bus = "Master"
			};
			parent.AddChild(p);
			p.GlobalPosition = position;
			p.Finished += p.QueueFree;
			p.Play();
		}

		public static void Step(Node parent, Vector3 pos, bool sprint)
		{
			Init();
			PlayAt(parent, Pick(_jog), pos, sprint ? 2f : -1f, 55f, 6f, 0.95f + (float)Rng.NextDouble() * 0.12f);
		}

		public static void Jump(Node parent, Vector3 pos) { Init(); PlayAt(parent, Pick(_jump), pos, 0f, 55f, 6f); }
		public static void Land(Node parent, Vector3 pos) { Init(); PlayAt(parent, Pick(_land), pos, 2f, 60f, 7f); }

		/// <summary>Explosion de grenade : grave et longue, audible de très loin.</summary>
		public static void Boom(Node parent, Vector3 pos, float gain) { Init(); PlayAt(parent, _boom, pos, 4f + 6f * gain, 340f, 26f, 0.92f + (float)Rng.NextDouble() * 0.12f); }

		/// <summary>Passage d'un téléporteur (à la sortie).</summary>
		public static void Teleport(Node parent, Vector3 pos) { Init(); PlayAt(parent, _teleport, pos, 0f, 50f, 10f, 1f); }

		/// <summary>Objet d'arène ramassé (arme, soin, bouclier, munitions).</summary>
		public static void Pickup(Node parent, Vector3 pos) { Init(); PlayAt(parent, _pickup, pos, -3f, 30f, 8f, 1f); }

		/// <summary>Petit « bip » d'un ping d'équipe.</summary>
		public static void Ping(Node parent, Vector3 pos) { Init(); PlayAt(parent, _ping, pos, -2f, 80f, 40f, 1f); }

		/// <summary>Détonation sèche et aiguë d'une grenade flash.</summary>
		public static void Bang(Node parent, Vector3 pos) { Init(); PlayAt(parent, _bang, pos, 9f, 280f, 22f, 0.95f + (float)Rng.NextDouble() * 0.1f); }

		/// <summary>Coup de feu : audible de loin (250 m), très fort de près.</summary>
		public static void Shot(Node parent, Vector3 pos, bool light, bool local)
		{
			Init();
			PlayAt(parent, light ? _shotLight : _shot, pos, local ? 0f : 8f, 260f, 18f, 0.92f + (float)Rng.NextDouble() * 0.16f);
		}

		private static AudioStream _shotgunFire, _shotgunPump;
		/// <summary>Délai entre le coup et le bruit de la pompe (l'animation de tir du PeaceMaker pompe juste après le recul).</summary>
		private const float PumpDelay = 0.32f;

		private const string ShotgunFirePath = "res://assets/sounds/Weapon_shoot/660299__hyperix6__shotgun-fire.wav";
		private const string ShotgunPumpPath = "res://assets/sounds/Weapon_Reload/shotgun_reload.mp3";
		private static bool _shotgunWarned;

		/// <summary>Charge les sons du PeaceMaker à l'arrivée dans la partie : le premier tir n'attend pas la lecture du fichier (1,5 Mo).</summary>
		public static void PreloadWeaponSounds()
		{
			_shotgunFire ??= LoadSound(ShotgunFirePath);
			_shotgunPump ??= LoadSound(ShotgunPumpPath);
		}

		private static AudioStream LoadSound(string path)
		{
			var s = ResourceLoader.Exists(path) ? GD.Load<AudioStream>(path) : null;
			if (s == null && !_shotgunWarned)
			{
				_shotgunWarned = true;
				GD.PushWarning($"[GameAudio] son introuvable ou non importé : {path} (le jeu utilise le son synthétisé à la place)");
			}
			return s;
		}

		/// <summary>
		/// PeaceMaker : vrai coup de fusil à pompe (« Shotgun Fire », hyperix6, CC0), puis la pompe qu'on actionne pour réarmer.
		/// Si le coup de feu manque, on joue le coup synthétisé, mais la pompe reste jouée.
		/// </summary>
		public static void PeacemakerShot(Node parent, Vector3 pos, bool local)
		{
			if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
			PreloadWeaponSounds();
			Openesport.Diagnostics.LagTracer.Event(_shotgunFire != null ? "son du PeaceMaker" : "son du PeaceMaker absent : coup synthétisé");
			if (_shotgunFire != null) PlayAt(parent, _shotgunFire, pos, local ? -3f : 5f, 260f, 18f, 0.97f + (float)Rng.NextDouble() * 0.06f);
			else Shot(parent, pos, false, local);
			if (_shotgunPump == null) return;
			var timer = parent.GetTree()?.CreateTimer(PumpDelay);
			if (timer != null) timer.Timeout += () => PlayAt(parent, _shotgunPump, pos, local ? -4f : 0f, 40f, 6f);
		}
	}
}
