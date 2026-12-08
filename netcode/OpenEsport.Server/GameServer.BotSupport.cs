using System;
using System.Collections.Generic;
using System.Diagnostics;
using OpenEsport.Core;

namespace OpenEsport.Server
{
	public sealed partial class GameServer
	{
		// Décisions lentes partagées entre tous les bots ; buffers de recherche réutilisés.
		private int _lootSearchBudget, _rescueSearchBudget;
		private long _botDecisionDeadline;
		private readonly List<int> _botSupportScratch = new List<int>(256);
		private readonly Dictionary<int, (ushort Owner, uint Until)> _botLootClaims = new();

		private static bool BotLongWeapon(byte id)
			=> id == ItemIds.Ak || id == ItemIds.Lmg63 || id == ItemIds.Sniper || id == ItemIds.C19;

		private static bool BotLoadoutReady(ServerPlayer p)
		{
			bool near = false, far = false;
			foreach (var w in p.Inventory.Weapons)
			{
				if (w == null || !BotUsable(p, w)) continue;
				if (BotLongWeapon(w.WeaponId)) far = true; else near = true;
			}
			return near && far;
		}

		// -1 : aucun remplacement utile. Un emplacement libre reste prioritaire.
		private static int BotWeaponReplacement(ServerPlayer p, LootItem item)
		{
			var inv = p.Inventory;
			if (!WorthTaking(inv, item.ItemId, item.Magazine)) return -1;
			int empty = Array.IndexOf(inv.Weapons, null);
			if (empty >= 0) return empty;
			bool far = BotLongWeapon(item.ItemId);
			int worst = -1;
			for (int i = 0; i < inv.Weapons.Length; i++)
			{
				var w = inv.Weapons[i];
				if (BotLongWeapon(w.WeaponId) != far) continue;
				if (worst < 0 || w.Tier < inv.Weapons[worst].Tier) worst = i;
			}
			if (worst >= 0)
				return item.Tier > inv.Weapons[worst].Tier || !BotUsable(p, inv.Weapons[worst]) ? worst : -1;
			// Les deux armes couvrent la même distance : remplacer la moins bonne pour compléter.
			return inv.Weapons[0].Tier <= inv.Weapons[1].Tier ? 0 : 1;
		}

		private static int BotCombatSlot(ServerPlayer p, float distance)
		{
			// Marge autour de 18 m pour ne pas ranger/sortir les armes à chaque pas de l'adversaire.
			bool preferFar = distance > 18f;
			if (p.Inventory.Active != null && distance > 15f && distance < 21f) preferFar = BotLongWeapon(p.Inventory.Active.WeaponId);
			int best = -1; float score = float.MinValue;
			for (int i = 0; i < p.Inventory.Weapons.Length; i++)
			{
				var w = p.Inventory.Weapons[i];
				if (w == null || !BotUsable(p, w)) continue;
				var d = WeaponDefs.Get(w.WeaponId);
				float s = (BotLongWeapon(w.WeaponId) == preferFar ? 10f : 0f) + w.Tier;
				if (d.Melee && distance > d.Range) s -= 30f;
				if (!d.Melee && w.Magazine == 0) s -= 20f;
				if (s > score) { score = s; best = i; }
			}
			return best;
		}

		private void IgnoreBotLoot(BotBrain b)
		{
			b.IgnoredLoot = b.LootIdx;
			b.IgnoreLootUntil = _tick + (uint)(_m.TickRate * 10);
			b.LootIdx = -1;
		}

		private void ChooseBotLoot(ServerPlayer p, BotBrain b, Vec3 pos)
		{
			var inv = p.Inventory;
			// Rendre la place aux munitions des armes conservées, une pile par décision.
			for (int i = inv.Items.Count - 1; i >= 0; i--)
			{
				var itemDef = ItemDefs.Get(inv.Items[i].Id);
				if (itemDef?.Kind != ItemKind.Ammo) continue;
				bool used = false;
				foreach (var w in inv.Weapons)
					if (w != null && WeaponDefs.Get(w.WeaponId)?.AmmoType == itemDef.AmmoType) used = true;
				if (!used && inv.DropItem(i, out var dropped)) { DropLootAround(dropped, pos); SendInventory(p); break; }
			}
			bool ready = BotLoadoutReady(p), armed = false, low = false, full = true;
			foreach (var w in inv.Weapons)
			{
				if (w == null) continue;
				armed |= BotUsable(p, w);
				var d = WeaponDefs.Get(w.WeaponId);
				if (d == null || d.Melee) continue;
				int count = inv.GetAmmo(d.AmmoType);
				low |= count < d.Reserve(2);
				full &= count >= d.Reserve(4);
			}
			if (low) b.StockAmmo = true; else if (full) b.StockAmmo = false;
			float radius = !armed ? 130f : !ready ? 70f : b.StockAmmo ? 35f : 12f;
			// blessé sans rien d'utile dans le sac : il part chercher des soins plus loin
			bool needHeal = armed && BotNeedsHeal(p) && BotBestHeal(p) == 0;
			// réserve de soins : au moins BotHealReserve soins de vie et autant de bouclier ; une place du sac leur est gardée tant qu'il n'en a pas
			int healStock = HealStock(inv, false), shieldStock = HealStock(inv, true);
			bool lowHeal = armed && healStock < BotHealReserve, lowShield = armed && inv.ShieldTier >= 0 && shieldStock < BotHealReserve;      // une fois armé
			int reserved = (healStock == 0 ? 1 : 0) + (inv.ShieldTier >= 0 && shieldStock == 0 ? 1 : 0);
			int freeSlots = inv.Capacity - inv.BagUsed - reserved;
			if (lowHeal || lowShield) radius = MathF.Max(radius, 20f);
			if (needHeal) radius = MathF.Max(radius, 50f);
			else if (armed && p.Legend == (byte)LegendId.Solace) radius = MathF.Max(radius, 25f);      // la médecin fait des réserves pour l'équipe
			_botSupportScratch.Clear();
			_lootGrid.Query(pos.X, pos.Z, radius, _botSupportScratch);
			int best = -1; float bestScore = float.MaxValue;
			// Rotation du début : même les cellules très chargées sont parcourues sur plusieurs recherches.
			int n = _botSupportScratch.Count;
			int start = n == 0 ? 0 : b.Rng.Next(n);
			for (int k = 0; k < Math.Min(n, 128); k++)
			{
				int idx = _botSupportScratch[(start + k) % n] - LootIdBase;
				if (idx < 0 || idx >= _lootHigh || !_loot[idx].Active || (idx == b.IgnoredLoot && _tick < b.IgnoreLootUntil)) continue;
				var loot = _loot[idx]; var item = loot.Item; var d = ItemDefs.Get(item.ItemId);
				if (d == null) continue;
				float distance = FlatDistance(pos, loot.Pos);
				if (distance > radius || (_zone != null && _zone.Phase != ZonePhase.None && !_zone.Inside(loot.Pos.X, loot.Pos.Z))) continue;
				bool wanted = false; float weight = 1f;
				switch (d.Kind)
				{
					case ItemKind.Chest: wanted = item.Count == 0 && (!ready || b.StockAmmo || distance < 8f); weight = armed ? 1.3f : 0.8f; break;
					case ItemKind.Weapon: wanted = (!ready || distance <= 12f) && BotWeaponReplacement(p, item) >= 0; weight = armed ? 1f : 0.4f; break;
					case ItemKind.Backpack: wanted = distance <= 12f && d.BackpackLevel > inv.BackpackLevel; break;
					case ItemKind.Shield: wanted = distance <= 12f && item.Tier > inv.ShieldTier; break;
					case ItemKind.Grenade: wanted = armed && distance <= 8f && (freeSlots > 0 || inv.GrenadeStacks < InventoryState.GrenadeSlots) && inv.CountOf(d.Id) < d.StackSize; break;
					case ItemKind.Optic: wanted = armed && distance <= 8f && inv.Active != null && ItemDefs.Get(inv.Active.WeaponId).AcceptsOptic && inv.Active.OpticId == ItemIds.None; break;
					case ItemKind.Consumable:
					{
						bool room = inv.BagUsed < inv.Capacity || inv.CountOf(d.Id) % d.StackSize != 0;
						bool useful = Consumables.Useful(d.Id, p.Health, p.Shield, inv.ShieldTier);
						var fx = Consumables.Of(d.Id);
						bool restock = (fx.Heal > 0f && lowHeal) || (fx.Shield > 0f && lowShield);      // il complète sa réserve
						// blessé : tout soin utile, de loin ; sinon il fait des réserves de ce qui passe près de lui
						bool medic = p.Legend == (byte)LegendId.Solace;
						wanted = room && (needHeal ? useful : restock || distance <= (medic ? 25f : 12f) && inv.CountOf(d.Id) < d.StackSize * (medic ? 2 : 1));
						weight = needHeal ? 0.45f : restock ? 0.7f : 0.9f;
						break;
					}
					case ItemKind.Ammo:
						foreach (var w in inv.Weapons)
						{
							var wd = w == null ? null : WeaponDefs.Get(w.WeaponId);
							if (wd == null || wd.Melee || wd.AmmoType != d.AmmoType) continue;
							wanted |= b.StockAmmo && inv.GetAmmo(d.AmmoType) < wd.Reserve(4)
								&& (freeSlots > 0 || inv.CountOf(d.Id) % d.StackSize != 0);
						}
						weight = 0.7f; break;
				}
				if (!wanted) continue;
				float score = distance * weight + MathF.Abs(loot.Pos.Y - pos.Y) * 3f;
				if (idx == b.LootIdx) score *= 0.75f;
				if (score >= bestScore) continue;
				if (_botLootClaims.TryGetValue(idx, out var claim) && claim.Owner != p.Id && _slots[claim.Owner] != null && _slots[claim.Owner].Alive && _tick < claim.Until) continue;
				if (HumanClaims(p, loot.Pos)) continue;
				best = idx; bestScore = score;
			}
			if (b.LootIdx >= 0 && b.LootIdx != best && _botLootClaims.TryGetValue(b.LootIdx, out var old) && old.Owner == p.Id) _botLootClaims.Remove(b.LootIdx);
			b.LootIdx = best;
			if (best >= 0) _botLootClaims[best] = (p.Id, _tick + (uint)(_m.TickRate * 2));
		}

		/// <summary>Un coéquipier vivant à moins de <paramref name="radius"/> m a perdu de la vie.</summary>
		private bool TeammateHurtNear(ServerPlayer p, float radius)
		{
			foreach (var q in _players)
				if (q != p && q.Alive && !q.Downed && q.Team == p.Team && q.Health < 85f && FlatDistance(q.State.Pos, p.State.Pos) < radius) return true;
			return false;
		}

		/// <summary>Soins que chaque bot garde en réserve : de vie, et de bouclier s'il en porte un.</summary>
		private const int BotHealReserve = 3;

		/// <summary>Soins du sac qui rendent de la vie (ou du bouclier) ; les soins mixtes comptent pour les deux.</summary>
		private static int HealStock(InventoryState inv, bool shield)
		{
			int n = 0;
			for (byte id = ItemIds.HealSmall; id <= ItemIds.BothBig; id++)
			{
				var e = Consumables.Of(id);
				if (shield ? e.Shield > 0f : e.Heal > 0f) n += inv.CountOf(id);
			}
			return n;
		}

		private static int HealCount(InventoryState inv)
		{
			int n = 0;
			for (byte id = ItemIds.HealSmall; id <= ItemIds.BothBig; id++) n += inv.CountOf(id);
			return n;
		}

		/// <summary>
		/// Solace veille sur les soins de son équipe : un coéquipier tout près qui n'a presque plus de soins en reçoit un des siens
		/// (dans son sac pour un bot, à ses pieds pour un joueur), tant qu'elle en garde pour elle.
		/// </summary>
		private void BotShareHeals(ServerPlayer p, BotBrain b, float dt)
		{
			b.ShareTimer -= dt;
			if (b.ShareTimer > 0f) return;
			b.ShareTimer = 2f;
			if (HealCount(p.Inventory) < 3) return;
			foreach (var q in _players)
			{
				if (q == p || !q.Alive || q.Downed || q.Team != p.Team || FlatDistance(q.State.Pos, p.State.Pos) > 6f || HealCount(q.Inventory) >= 2) continue;
				// le soin le plus utile pour lui parmi ceux qu'elle a en double
				byte give = 0;
				for (byte id = ItemIds.HealSmall; id <= ItemIds.BothBig; id++)
					if (p.Inventory.CountOf(id) >= 2 && (give == 0 || Consumables.Useful(id, q.Health, q.Shield, q.Inventory.ShieldTier))) give = id;
				if (give == 0 || !p.Inventory.RemoveOne(give)) return;
				var item = LootItem.Of(give);
				if (!q.IsBot || !q.Inventory.TryPickup(ref item, new List<LootItem>())) DropLootAround(LootItem.Of(give), q.State.Pos);
				else SendInventory(q);
				SendInventory(p);
				b.ShareTimer = 12f;
				Log($"{p.Name} donne un soin à {q.Name}");
				return;
			}
		}

		/// <summary>Le bot est assez blessé pour vouloir se soigner (vie ou bouclier entamés).</summary>
		private static bool BotNeedsHeal(ServerPlayer p)
		{
			float max = Consumables.ShieldMaxOf(p.Inventory.ShieldTier);
			return p.Health < 75f || (max > 0f && p.Shield < max * 0.5f);
		}

		/// <summary>
		/// Le meilleur soin du sac pour l'état du bot : celui qui rend le plus de points par seconde d'utilisation (sans compter ce qui déborderait).
		/// 0 si rien n'est utile ou si le gain est trop petit pour valoir le temps passé.
		/// </summary>
		private static byte BotBestHeal(ServerPlayer p)
		{
			var inv = p.Inventory;
			float shieldMax = Consumables.ShieldMaxOf(inv.ShieldTier);
			float missH = 100f - p.Health, missS = MathF.Max(0f, shieldMax - p.Shield);
			byte best = 0; float bestScore = 0f;
			for (byte id = ItemIds.HealSmall; id <= ItemIds.BothBig; id++)
			{
				if (inv.CountOf(id) <= 0 || !Consumables.Useful(id, p.Health, p.Shield, inv.ShieldTier)) continue;
				var e = Consumables.Of(id);
				float gain = MathF.Min(missH, e.Heal >= ConsumableEffect.Full ? 100f : e.Heal) + MathF.Min(missS, e.Shield >= ConsumableEffect.Full ? shieldMax : e.Shield);
				if (gain < 15f && p.Health > 40f) continue;
				float score = gain / MathF.Max(0.5f, e.Seconds);
				if (score > bestScore) { bestScore = score; best = id; }
			}
			return best;
		}

		/// <summary>Commence un soin si le bot en a besoin et le peut (pas en plein échange de tirs à découvert). Vrai s'il a commencé.</summary>
		private bool BotTryHeal(ServerPlayer p, BotBrain b, bool exposedFight, float dt)
		{
			b.HealTimer -= dt;
			if (b.HealTimer > 0f || exposedFight || !p.Alive || p.Ride != null || p.Inventory.BombInHand) return false;
			bool combat = b.Target != null && b.Target.Alive && b.SinceSeen < 4f;
			bool calm = !combat || b.SinceSeen > 1.5f || b.Hiding;
			if (!calm || !BotNeedsHeal(p) || combat && p.Health >= 60f) return false;      // en combat : seulement s'il est bien entamé
			b.HealTimer = 0.5f;
			byte id = BotBestHeal(p);
			if (id == 0) return false;
			StartUse(p, id);
			if (p.UseId != 0 && combat) b.HealTimer = 6f;       // pas un soin après l'autre pendant un combat : il doit aussi se battre
			return p.UseId != 0;
		}

		private bool BotSheltered(Vec3 point, ServerPlayer enemy)
		{
			var eye = enemy.State.Pos + new Vec3(0, 1.6f, 0);
			var to = point + new Vec3(0, 1f, 0) - eye;
			float distance = to.Length();
			return distance > 0.1f && _world.Raycast(eye, to / distance, distance, out float wall) && wall < distance - 0.4f;
		}

		private bool BotRescueSafe(ServerPlayer p, ServerPlayer mate, bool protectedRevive)
		{
			if (_zone != null && _zone.Phase != ZonePhase.None && (!_zone.Inside(p.State.Pos.X, p.State.Pos.Z) || !_zone.Inside(mate.State.Pos.X, mate.State.Pos.Z))) return false;
			foreach (var fire in _fires)
				if (fire.Active && (FlatDistance(fire.Pos, p.State.Pos) < fire.Radius + 2f || FlatDistance(fire.Pos, mate.State.Pos) < fire.Radius + 2f)) return false;
			foreach (var grenade in _grenades)
				if (grenade.Active && grenade.Ability == AbilityKind.None && (FlatDistance(grenade.Pos, p.State.Pos) < grenade.Def.Radius + 3f || FlatDistance(grenade.Pos, mate.State.Pos) < grenade.Def.Radius + 3f)) return false;
			if (!protectedRevive && ((p.LastHurtTick != 0 && _tick - p.LastHurtTick < _m.TickRate * 2) || (mate.LastHurtTick != 0 && _tick - mate.LastHurtTick < _m.TickRate * 2))) return false;
			// Plafond strict des lignes de vue ; en cas de foule on préfère ne pas risquer le sauvetage.
			_botSupportScratch.Clear();
			_playerGrid.Query(mate.State.Pos.X, mate.State.Pos.Z, 90f, _botSupportScratch);
			int checkedEnemies = 0;
			foreach (int id in _botSupportScratch)
			{
				var enemy = _slots[id];
				if (enemy == null || !enemy.Alive || enemy.Downed || enemy.Team == p.Team || enemy.State.Stance == Stance.Plane) continue;
				if (FlatDistance(enemy.State.Pos, mate.State.Pos) > 90f) continue;
				var brain = (BotBrain)p.Brain;
				if (brain.RescueThreat == null || FlatDistance(enemy.State.Pos, mate.State.Pos) < FlatDistance(brain.RescueThreat.State.Pos, mate.State.Pos)) brain.RescueThreat = enemy;
				if (++checkedEnemies > 12) return false;
				if (protectedRevive)
				{
					if (FlatDistance(enemy.State.Pos, mate.State.Pos) < 8f) return false;
				}
				else if (!BotSheltered(p.State.Pos, enemy) || !BotSheltered(mate.State.Pos, enemy)) return false;
			}
			return true;
		}

		private bool BotReviveDome(ServerPlayer p, ServerPlayer mate)
		{
			foreach (var g in _gadgets)
				if (g.Active && g.Kind == GadgetKind.Dome && g.Life > (p.ReviveTarget == mate ? p.ReviveLeft : ReviveSecondsFor(p)) + 0.7f
					&& Vec3.DistanceSquared(g.Pos, p.State.Pos) < (g.Radius - 0.5f) * (g.Radius - 0.5f)
					&& Vec3.DistanceSquared(g.Pos, mate.State.Pos) < (g.Radius - 0.5f) * (g.Radius - 0.5f)) return true;
			return false;
		}

		private bool BotMateClaimed(ServerPlayer p, ServerPlayer mate)
		{
			foreach (var q in _players)
				if (q != p && q.Alive && !q.Downed && (q.ReviveTarget == mate || (q.IsBot && q.Brain is BotBrain brain && brain.Rescue == mate))) return true;
			return false;
		}

		/// <summary>Halden et Solace : la réanimation passe avant tout (combat, zone) ; ils y vont même sous le feu.</summary>
		private static bool RescueFirst(ServerPlayer p) => p.Legend == (byte)LegendId.Halden || p.Legend == (byte)LegendId.Solace;

		private bool TryBotRescue(ServerPlayer p, BotBrain b, float dt, bool zoneRun)
		{
			bool first = RescueFirst(p);
			if (!Royale || Phase != MatchPhase.Playing || (zoneRun && !first) || p.BlindLeft > 0f) { b.Rescue = null; return false; }
			if (p.Legend == (byte)LegendId.Solace && p.ReviveTarget != null) { b.Rescue = null; return false; }
			if (b.RescueTimer <= 0f && _rescueSearchBudget > 0 && Stopwatch.GetTimestamp() < _botDecisionDeadline)
			{
				var previous = b.Rescue;
				_rescueSearchBudget--; b.RescueTimer = 0.3f + (float)b.Rng.NextDouble() * 0.2f; b.RescueThreat = null;
				b.Rescue = null;
				float best = first ? 70f : 30f;
				foreach (var q in _players)
				{
					if (q == p || q.Team != p.Team || !q.Alive || !q.Downed) continue;
					float distance = FlatDistance(p.State.Pos, q.State.Pos);
					// il faut arriver avant que le coéquipier ne meure (Halden et Solace tentent leur chance plus tard que les autres)
					float needed = first ? distance / 6.5f + ReviveSecondsFor(p) * 0.6f : distance / 5f + ReviveSecondsFor(p) + 1f;
					if (distance >= best || q.Health * _opt.DownSeconds / 100f < needed || (BotMateClaimed(p, q) && !first)) continue;
					b.Rescue = q; best = distance;
				}
				if (b.Rescue != null)
				{
					if (b.Rescue != previous) b.RescueStartTick = _tick;
					bool special = p.Legend == (byte)LegendId.Solace || (p.Legend == (byte)LegendId.Halden && (p.State.TacCharges > 0 || b.DomeWait > 0f || BotReviveDome(p, b.Rescue)));
					b.RescueNeedsProtection = !BotRescueSafe(p, b.Rescue, false);
					if (b.RescueNeedsProtection && !first && (!special || !BotRescueSafe(p, b.Rescue, true))) b.Rescue = null;
				}
			}
			var mate = b.Rescue;
			if (b.RescueTimer < -0.25f) { b.Rescue = null; return false; } // ne pas poursuivre avec une évaluation périmée sous charge
			if (mate == null || !mate.Alive || !mate.Downed || (BotMateClaimed(p, mate) && !first)) { b.Rescue = null; return false; }
			if (_tick - b.RescueStartTick > _m.TickRate * ((first ? 30f : 15f) + _opt.ReviveSeconds)) { b.Rescue = null; b.RescueTimer = 3f; return false; }
			bool solace = p.Legend == (byte)LegendId.Solace;
			bool dome = BotReviveDome(p, mate);
			if (!first && !solace && !dome && !(p.Legend == (byte)LegendId.Halden && (p.State.TacCharges > 0 || b.DomeWait > 0f))
				&& ((p.LastHurtTick != 0 && _tick - p.LastHurtTick < _m.TickRate * 2) || (mate.LastHurtTick != 0 && _tick - mate.LastHurtTick < _m.TickRate * 2)))
			{ b.Rescue = null; return false; }
			float distanceToMate = FlatDistance(p.State.Pos, mate.State.Pos);
			Buttons buttons = Buttons.None; float forward = 0f;
			if (distanceToMate > 1.8f || MathF.Abs(p.State.Pos.Y - mate.State.Pos.Y) >= 2f)
			{
				var steer = Steer(p, b, mate.State.Pos, dt);
				if (b.PathFailed) { b.PathFailed = false; b.Rescue = null; b.RescueTimer = 3f; return false; }
				b.Yaw = MathF.Atan2(-(steer.X - p.State.Pos.X), -(steer.Z - p.State.Pos.Z));
				forward = 1f; buttons = Buttons.Sprint;
			}
			else
			{
				_nav ??= Navigation.For(_data);
				if (!_nav.LineClear(p.State.Pos, mate.State.Pos)) { b.Rescue = null; b.RescueTimer = 2f; return false; }
				// Halden pose son dôme sur le coéquipier dès qu'il le peut : il y est protégé et réanime plus vite (passif)
				if (p.Legend == (byte)LegendId.Halden && !dome && p.State.TacCharges > 0 && b.DomeWait <= 0f)
				{
					b.Yaw = MathF.Atan2(-(mate.State.Pos.X - p.State.Pos.X), -(mate.State.Pos.Z - p.State.Pos.Z));
					b.Pitch = -1.3f; buttons = Buttons.Tactical; b.DomeWait = 2f;
				}
				else if (first || dome || !b.RescueNeedsProtection)
				{
					var threat = b.Target ?? b.RescueThreat;
					if (solace && threat != null) b.Yaw = MathF.Atan2(-(threat.State.Pos.X - p.State.Pos.X), -(threat.State.Pos.Z - p.State.Pos.Z));
					buttons = Buttons.Interact | Buttons.Crouch;
				}
				else if (b.DomeWait <= 0f) { b.RescueTimer = 0f; b.Rescue = null; return false; }
			}
			b.LootIdx = -1;
			p.EnqueueInput(PlayerInput.Create(++b.Seq, forward, 0f, buttons, 0, b.Yaw, b.Pitch, _tick, PlayerInput.NoTarget));
			return true;
		}
	}
}
