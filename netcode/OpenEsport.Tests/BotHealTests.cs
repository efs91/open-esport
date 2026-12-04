using System;
using System.Collections.Generic;
using System.Linq;
using OpenEsport.Core;
using Xunit;

namespace OpenEsport.Tests
{
	/// <summary>Bots blessés : ils se soignent avec ce qu'ils ont dans le sac, et vont chercher des soins au sol quand ils n'en ont pas.</summary>
	[Collection("Network")]
	public class BotHealTests
	{
		private static (Rig rig, ushort bot) Setup(WorldData world)
		{
			var rig = new Rig(o => { o.FillBots = true; o.Match.MaxPlayers = 2; o.Match.TeamSize = 2; o.SpawnClusterRadius = 5; o.StartingLoadout = true; }, world);
			Assert.True(rig.WaitUntil(() => rig.Server.PlayerCount == 2, 6));
			var human = rig.Connect("Humain");
			Assert.True(rig.WaitPlaying(human));
			Assert.True(rig.WaitUntil(() => human.C.Roster.Count == 2, 3));
			var mate = human.C.Roster.First(r => r.IsBot && r.Team == human.C.TeamId);       // coéquipier : personne à combattre
			rig.Teleport(human, new Vec3(110f, 100f, 0f));
			return (rig, mate.Id);
		}

		[Fact]
		public void A_Hurt_Bot_Heals_With_What_Is_In_Its_Bag()
		{
			var (rig, id) = Setup(WorldData.CreateFlat(300, 100f));
			using var _ = rig;
			rig.OnServer(() =>
			{
				var p = rig.Server.GetPlayer(id);
				var item = LootItem.Of(ItemIds.HealBig); item.Count = 2;
				p.Inventory.TryPickup(ref item, new List<LootItem>());
				p.Health = 30f;
			});
			Assert.True(rig.WaitUntil(() => rig.Server.GetPlayer(id).Health > 70f, 20), $"le bot se soigne : {rig.Server.GetPlayer(id).Health} PV");
		}

		[Fact]
		public void A_Bot_Keeps_A_Reserve_Of_Heals_And_Shield_Heals()
		{
			var world = WorldData.CreateFlat(300, 100f);
			world.LootSpawns.Add(new LootSpawn { Pos = new Vec3(128f, 100f, 3f), ItemId = ItemIds.HealSmall, Mode = LootSpawn.ModeAlways });
			world.LootSpawns.Add(new LootSpawn { Pos = new Vec3(128f, 100f, -3f), ItemId = ItemIds.ShieldSmall, Mode = LootSpawn.ModeAlways });
			var (rig, id) = Setup(world);
			using var _ = rig;
			rig.OnServer(() => rig.Server.GetPlayer(id).State.Pos = new Vec3(112f, 100f, 0f));      // en pleine forme, à ~16 m des soins
			Assert.True(rig.WaitUntil(() =>
			{
				var inv = rig.Server.GetPlayer(id).Inventory;
				return inv.CountOf(ItemIds.HealSmall) > 0 && (inv.ShieldTier < 0 || inv.CountOf(ItemIds.ShieldSmall) > 0);
			}, 30), $"le bot complète sa réserve : {rig.Server.DebugBots()}");
		}

		[Fact]
		public void A_Hurt_Bot_Without_Heals_Goes_To_Pick_One_Up_And_Uses_It()
		{
			var world = WorldData.CreateFlat(300, 100f);
			world.LootSpawns.Add(new LootSpawn { Pos = new Vec3(125f, 100f, 0f), ItemId = ItemIds.HealBig, Mode = LootSpawn.ModeAlways });      // à ~25 m
			var (rig, id) = Setup(world);
			using var _ = rig;
			rig.OnServer(() => { var p = rig.Server.GetPlayer(id); p.State.Pos = new Vec3(100f, 100f, 0f); p.Health = 30f; });
			Assert.True(rig.WaitUntil(() => rig.Server.GetPlayer(id).Health > 70f, 30), $"le bot va chercher le soin et s'en sert : {rig.Server.GetPlayer(id).Health} PV — {rig.Server.DebugBots()}");
		}
	}
}
