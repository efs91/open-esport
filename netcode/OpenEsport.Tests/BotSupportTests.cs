using System;
using System.Collections.Generic;
using System.Linq;
using OpenEsport.Core;
using OpenEsport.Server;
using Xunit;

namespace OpenEsport.Tests
{
	[Collection("Network")]
	public class BotSupportTests
	{
		private static WorldData Flat()
		{
			var world = WorldData.CreateFlat(300, 100f);
			world.SpawnPoints.Add(new Vec3(0, 100, 0));
			return world;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void Bots_Open_Closed_Chests_And_Take_Their_Weapons(bool legends)
		{
			var world = Flat();
			world.LootSpawns.Add(new LootSpawn { Pos = new Vec3(5, 100, 0), Kind = LootSpawn.KindChest,
				HasChance = true, Chance = 1f, PoolIds = new[] { ItemIds.Ak }, PoolWeights = new[] { 1f } });
			using var rig = new Rig(o => { o.FillBots = true; o.MaxBots = 1; o.Match.MaxPlayers = 2; o.Match.TeamSize = 1; o.SpawnClusterRadius = 0; o.Legends = legends; }, world);
			Assert.True(rig.WaitUntil(() => rig.Server.BotsWithWeapon == 1, 12), rig.Server.DebugBots());
			Assert.Contains(rig.Server.GetPlayer(0).Inventory.Weapons, w => w?.WeaponId == ItemIds.Ak);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void An_Upgrade_Replaces_The_Same_Weapon_Role_And_Keeps_The_Close_Weapon(bool legends)
		{
			using var rig = new Rig(o => { o.FillBots = true; o.MaxBots = 1; o.Match.MaxPlayers = 2; o.Legends = legends; o.SpawnClusterRadius = 0; }, Flat());
			Assert.True(rig.WaitUntil(() => rig.Server.BotCount == 1, 3));
			rig.OnServer(() =>
			{
				var p = rig.Server.GetPlayer(0);
				p.State = PlayerMovement.Spawn(new Vec3(0, 100, 0), rig.Collision);
				p.Inventory = new InventoryState();
				foreach (byte id in new[] { ItemIds.Ak, ItemIds.Smg45, ItemIds.AmmoRifle, ItemIds.Ammo9mm })
				{
					var item = LootItem.Of(id); item.Count = 100;
					p.Inventory.TryPickup(ref item, new List<LootItem>());
				}
				p.Inventory.SelectSlot(1); // le remplacement ne doit pas sacrifier l'arme active de proximité
				var upgrade = LootItem.Of(ItemIds.Sniper); upgrade.Tier = 3;
				rig.Server.SpawnLootAt(upgrade, new Vec3(4, 100, 0));
				var armor = LootItem.Of(ItemIds.Shield); armor.Tier = 3;
				rig.Server.SpawnLootAt(armor, new Vec3(5, 100, 1));
				rig.Server.SpawnLootAt(LootItem.Of(ItemIds.Backpack3), new Vec3(5, 100, -1));
			});
			Assert.True(rig.WaitUntil(() =>
			{
				var inv = rig.Server.GetPlayer(0).Inventory;
				return inv.Weapons.Any(w => w?.WeaponId == ItemIds.Sniper && w.Tier == 3) && inv.ShieldTier == 3 && inv.BackpackLevel == 3;
			}, 14), rig.Server.DebugBots());
			Assert.Contains(rig.Server.GetPlayer(0).Inventory.Weapons, w => w?.WeaponId == ItemIds.Smg45);
		}

		[Theory]
		[InlineData(0, false, true, true)]
		[InlineData(0, true, false, true)]
		[InlineData((byte)LegendId.Solace, true, true, true)]
		[InlineData((byte)LegendId.Halden, true, true, true)]
		[InlineData((byte)LegendId.Halden, true, false, false)]
		[InlineData((byte)LegendId.Halden, false, true, false)]
		public void Bots_Revive_Safely_Or_Use_Their_Legend_Protection(byte legend, bool exposed, bool shouldRevive, bool tacticalAvailable)
		{
			using var rig = new Rig(o =>
			{
				o.Royale = true; o.Legends = legend != 0; o.FillBots = true; o.MaxBots = 1; o.LegendPickSeconds = 0.1f;      // choix des légendes : aussitôt fini (la légende du bot est imposée plus bas)
				o.Match.MaxPlayers = 3; o.Match.TeamSize = 2; o.MinPlayers = 2; o.LobbyCountdown = 0.1f;
				o.EndLinger = 100; o.DownSeconds = 60; o.ReviveSeconds = 1f;
			}, Flat());
			var human = rig.Connect("Allié"); var enemy = rig.Connect("Adversaire");
			Assert.True(rig.WaitPlaying(human)); Assert.True(rig.WaitPlaying(enemy));
			Assert.True(rig.WaitUntil(() => rig.Server.Phase == MatchPhase.Playing && rig.Server.BotCount == 1, 5));
			Assert.True(rig.WaitUntil(() => human.C.Roster.Any(r => r.IsBot), 3));
			var id = human.C.Roster.First(r => r.IsBot).Id;
			rig.OnServer(() =>
			{
				var bot = rig.Server.GetPlayer(id); var mate = rig.Server.GetPlayer(human.C.PlayerId); var foe = rig.Server.GetPlayer(enemy.C.PlayerId);
				mate.Team = bot.Team; foe.Team = (byte)(bot.Team + 1);
				bot.Legend = legend; bot.LegendKept = false; bot.Inventory = new InventoryState();
				bot.State = PlayerMovement.Spawn(new Vec3(1.7f, 100, 0), rig.Collision);
				mate.State = PlayerMovement.Spawn(new Vec3(0, 100, 0), rig.Collision);
				foe.State = PlayerMovement.Spawn(new Vec3(exposed ? 20 : 140, 100, 0), rig.Collision);
			});
			rig.Run(0.2); // la grille des menaces doit refléter les positions avant le sauvetage
			rig.OnServer(() =>
			{
				var bot = rig.Server.GetPlayer(id);
				if (!tacticalAvailable) { bot.State.TacCharges = 0; bot.State.TacCd = 60; bot.KeptCharges = 0; bot.KeptTacCd = 60; }
				var mate = rig.Server.GetPlayer(human.C.PlayerId); mate.Downed = true; mate.State.Stance = Stance.Downed; mate.Health = 100;
			});
			if (legend == (byte)LegendId.Halden && exposed && tacticalAvailable)
				Assert.True(rig.WaitUntil(() => human.C.Gadgets.Any(g => g.Kind == GadgetKind.Dome), 4), "Halden doit déployer son dôme avant de réanimer à découvert");
			if (legend == (byte)LegendId.Solace)
				Assert.True(rig.WaitUntil(() => human.C.Gadgets.Any(g => g.Kind == GadgetKind.ReviveWall), 4), "Solace doit protéger la réanimation avec son mur");
			if (shouldRevive) Assert.True(rig.WaitUntil(() => !rig.Server.GetPlayer(human.C.PlayerId).Downed, 8), rig.Server.DebugBots());
			else { rig.Run(3); Assert.True(rig.Server.GetPlayer(human.C.PlayerId).Downed); }
		}
	}
}
