using System;
using System.Collections.Generic;
using System.IO;
using LiteNetLib;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	/// <summary>
	/// Lobby d'attente (tous les modes, hors tournoi) : pendant le compte à rebours, les joueurs sont sur une petite carte à part (lobby.world, copie du 1 VS 1),
	/// avec toutes les armes au sol pour les essayer. On peut s'y battre ; un joueur tué revient au bout de 5 s. Rien n'y compte (statistiques,
	/// succès, comptes) : tout est remis à zéro au départ de la partie. Les bots n'y sont pas (ils sont ajoutés après le compte à rebours).
	/// À la fin du compte à rebours, le serveur passe sur la carte de la partie et le dit aux joueurs (<see cref="MapChange"/>), sans couper la connexion.
	/// </summary>
	public sealed partial class GameServer
	{
		public const float LobbyRespawnSeconds = 5f;
		/// <summary>Après le lobby : temps passé sur la carte de la partie (chargement compris) avant le choix des légendes ou la présentation.</summary>
		private const float MapPreviewSeconds = 8f;
		/// <summary>Toutes les combien de secondes les armes prises au lobby sont reposées.</summary>
		private const float LobbyRestockSeconds = 15f;

		private WorldData _matchData, _lobbyData;
		private StaticWorld _matchWorld, _lobbyWorld;
		private uint _matchChecksum, _lobbyChecksum;
		private bool _inLobbyWorld;
		private readonly List<(LootItem Item, Vec3 Pos)> _lobbySlots = new();
		private float _lobbyRestock;

		/// <summary>On est au lobby : on s'y bat, sans que rien ne compte.</summary>
		private bool LobbyArena => _inLobbyWorld && Phase == MatchPhase.Lobby;

		/// <summary>Clé de la carte où sont les joueurs en ce moment (réponse à la requête « STATUS » : le jeu charge celle-là).</summary>
		private string CurrentMapKey => _inLobbyWorld ? Maps.Lobby.Key : Maps.KeyOfFile(_opt.WorldPath);

		/// <summary>Au démarrage : charge la carte du lobby (tous les modes, hors tournoi) et y place les joueurs.</summary>
		private void SetupLobbyWorld()
		{
			if (!Phased || _opt.Tournament != 0 || !string.IsNullOrEmpty(_opt.TournamentMatch) || string.IsNullOrEmpty(_opt.WorldPath) || _opt.LobbyWorldPath == "none") return;
			string path = !string.IsNullOrEmpty(_opt.LobbyWorldPath) ? _opt.LobbyWorldPath
				: Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_opt.WorldPath)) ?? ".", Maps.Lobby.File);
			if (!File.Exists(path)) { Log("Pas de lobby (carte introuvable : " + path + ")"); return; }
			try { _lobbyData = WorldData.LoadFile(path); }
			catch (Exception e) { Log("Lobby impossible à charger : " + e.Message); _lobbyData = null; return; }
			_matchData = _data; _matchWorld = _world; _matchChecksum = _worldChecksum;
			_lobbyWorld = new StaticWorld(_lobbyData);
			_lobbyChecksum = _lobbyData.Checksum();
			UseWorld(true);
			Log($"Lobby d'attente : {path}");
		}

		/// <summary>Passe le serveur sur la carte du lobby ou sur celle de la partie (collisions, origine des positions, grilles de proximité).</summary>
		private void UseWorld(bool lobby)
		{
			if (_lobbyData == null) return;
			_inLobbyWorld = lobby;
			_data = lobby ? _lobbyData : _matchData;
			_world = lobby ? _lobbyWorld : _matchWorld;
			_worldChecksum = lobby ? _lobbyChecksum : _matchChecksum;
			_quant = new Quantizer(_data.MinX, _data.MinHeight - 32f, _data.MinZ);
			_playerGrid = new SpatialGrid(_data.MinX, _data.MinZ, _data.MaxX, _data.MaxZ, 64f);
			_lootGrid = new SpatialGrid(_data.MinX, _data.MinZ, _data.MaxX, _data.MaxZ, 64f);
			_lootDirty = true;
		}

		// ------------------------------------------------------------------ armes au sol

		/// <summary>Toutes les armes du jeu alignées au milieu du lobby, chacune avec ses munitions, de niveaux variés.</summary>
		private void SpawnLobbyLoot()
		{
			_lobbySlots.Clear();
			var weapons = new List<byte>();
			foreach (var d in ItemDefs.All) if (d.Kind == ItemKind.Weapon) weapons.Add(d.Id);
			float cx = (_data.MinX + _data.MaxX) * 0.5f, cz = (_data.MinZ + _data.MaxZ) * 0.5f;
			float step = 1.6f, start = cx - (weapons.Count - 1) * step * 0.5f;
			for (int i = 0; i < weapons.Count; i++)
			{
				var item = LootItem.Of(weapons[i]);
				item.Tier = (byte)(i % 4);
				float x = start + i * step;
				_lobbySlots.Add((item, new Vec3(x, LootGroundY(x, cz - 0.6f, 2f), cz - 0.6f)));
				var w = WeaponDefs.Get(weapons[i]);
				if (w != null && w.AmmoType != 0)
				{
					var ammo = LootItem.Of(ItemDefs.AmmoItemFor(w.AmmoType));
					ammo.Count = (ushort)Math.Max(ammo.Count, (ushort)60);
					_lobbySlots.Add((ammo, new Vec3(x, LootGroundY(x, cz + 0.6f, 2f), cz + 0.6f)));
				}
			}
			foreach (var (item, pos) in _lobbySlots) AddLoot(item, pos);
			_lobbyRestock = LobbyRestockSeconds;
		}

		/// <summary>Repose les armes et munitions prises (emplacement vide), régulièrement.</summary>
		private void TickLobbyRestock(float dt)
		{
			_lobbyRestock -= dt;
			if (_lobbyRestock > 0f) return;
			_lobbyRestock = LobbyRestockSeconds;
			foreach (var (item, pos) in _lobbySlots)
			{
				bool there = false;
				for (int i = 0; i < _lootHigh && !there; i++)
					if (_loot[i].Active && _loot[i].Item.ItemId == item.ItemId && Vec3.DistanceSquared(_loot[i].Pos, pos) < 1f) there = true;
				if (!there) AddLoot(item, pos);
			}
		}

		// ------------------------------------------------------------------ combat au lobby

		/// <summary>Tué au lobby : il perd ce qu'il porte et revient dans 5 s. Aucune statistique.</summary>
		private void LobbyKill(ServerPlayer killer, ServerPlayer victim, byte weaponId)
		{
			victim.Alive = false;
			victim.Downed = false;
			victim.Health = 0f;
			victim.Shield = 0f;
			victim.UseId = 0;
			victim.Reloading = false;
			victim.Inventory = new InventoryState();
			SendInventory(victim);
			victim.RespawnTick = _tick + (uint)(LobbyRespawnSeconds * _m.TickRate);
			var feed = new ServerEvent { Type = EventType.KillFeed, A = killer?.Id ?? victim.Id, B = victim.Id, C = weaponId };
			foreach (var h in _humans) SendEvent(h, feed);
		}

		private void LobbyRespawns()
		{
			foreach (var p in _players)
			{
				if (p.Alive || _tick < p.RespawnTick) continue;
				p.Alive = true;
				p.Health = 100f;
				p.Shield = 0f;
				p.UseId = 0;
				p.Inventory = new InventoryState();
				p.State = PlayerMovement.Spawn(PickSpawn(), _world);
				p.ShotCooldown = 0f;
				SendInventory(p);
				SendEvent(p, new ServerEvent { Type = EventType.Respawned, Pos = p.State.Pos });
			}
		}

		// ------------------------------------------------------------------ départ : la carte de la partie

		/// <summary>Fin du compte à rebours : tout le monde passe sur la carte de la partie, les mains vides et en pleine forme.</summary>
		private void LeaveLobbyWorld()
		{
			if (!_inLobbyWorld) return;
			ClearProjectiles();
			ClearGrenades();
			ClearGadgets();
			ClearLoot();
			_lobbySlots.Clear();
			UseWorld(false);
			SpawnInitialLoot();
			foreach (var p in _players)
			{
				p.Alive = true; p.Downed = false; p.Health = 100f; p.Shield = 0f; p.UseId = 0; p.Reloading = false;
				p.RespawnTick = 0; p.LastAttacker = null; p.ShotCooldown = 0f;
				p.Inventory = new InventoryState();
				p.State = PlayerMovement.Spawn(Modal ? ModalSpawn(p) : PickSpawn(), _world);
				if (Modal) ApplyKit(p, _mode.KitFor(p));      // modes à équipement : le kit de sa classe, comme à l'arrivée dans la salle d'attente
				if (p.Peer == null) continue;
				var change = new MapChange
				{
					Key = Maps.KeyOfFile(_opt.WorldPath), WorldChecksum = _worldChecksum,
					MinX = _quant.MinX, MinY = _quant.MinY, MinZ = _quant.MinZ, Spawn = p.State.Pos, Tick = _tick,
				};
				_tmp.Reset();
				change.Write(_tmp);
				p.Peer.Send(_tmp.Buffer, 0, _tmp.ByteLength, DeliveryMethod.ReliableOrdered);
				SendInventory(p);
			}
			Log("Fin du lobby : passage sur la carte de la partie");
		}

		/// <summary>Retour au lobby après une partie (serveur qui ne s'arrête pas à la fin).</summary>
		private void BackToLobbyWorld()
		{
			if (_lobbyData == null || _inLobbyWorld) return;
			UseWorld(true);
		}
	}
}
