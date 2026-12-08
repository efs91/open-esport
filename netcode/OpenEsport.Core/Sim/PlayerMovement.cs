using System;

namespace OpenEsport.Core
{
	/// <summary>
	/// Déplacement d'un joueur pour un tick. C'est LE code de référence : le serveur l'exécute pour décider,
	/// le client l'exécute pour prédire. Il ne dépend d'aucun moteur.
	/// </summary>
	public static class PlayerMovement
	{
		/// <param name="speedScale">Multiplicateur de vitesse de déplacement (à mains nues : <see cref="GameBalance.UnarmedMultiplier"/>). Le serveur et le client le calculent de la même façon, d'après l'arme en main.</param>
		public static void Step(ref PlayerState s, in PlayerInput inp, IWorld world, float dt, float speedScale = 1f)
		{
			bool jumpHeld = inp.Has(Buttons.Jump);
			bool jumpPressed = jumpHeld && (s.PrevButtons & (ushort)Buttons.Jump) == 0;
			bool tacticalPressed = inp.Has(Buttons.Tactical) && (s.PrevButtons & (ushort)Buttons.Tactical) == 0;
			bool ultimatePressed = inp.Has(Buttons.Ultimate) && (s.PrevButtons & (ushort)Buttons.Ultimate) == 0;
			bool interactPressed = inp.Has(Buttons.Interact) && (s.PrevButtons & (ushort)Buttons.Interact) == 0;
			bool crouchPressed = inp.Has(Buttons.Crouch) && (s.PrevButtons & (ushort)Buttons.Crouch) == 0;
			bool firePressed = inp.Has(Buttons.Fire) && (s.PrevButtons & (ushort)Buttons.Fire) == 0;
			bool crouchHeld = inp.Has(Buttons.Crouch);
			bool sprintHeld = inp.Has(Buttons.Sprint);
			s.PrevButtons = inp.ButtonBits;

			float sy = MathF.Sin(inp.Yaw), cy = MathF.Cos(inp.Yaw);

			// légendes : recharges, déclenchement des capacités, grappin, vitesse dans le vide ou pendant la pose d'une faille
			LegendSim.Tick(ref s, inp, world, dt, tacticalPressed, ultimatePressed, firePressed);
			if (LegendSim.Grappling(s)) { LegendSim.StepGrapple(ref s, inp, world, dt, jumpPressed, crouchPressed, firePressed); return; }
			speedScale *= LegendSim.SpeedScale(s);

			if (s.RiftDur > 0f) { StepRiftTransit(ref s, world, dt); return; }
			if (s.Stance == Stance.Plane) { StepPlane(ref s, dt, jumpPressed, world); return; }
			if (s.Stance == Stance.Downed) { StepDowned(ref s, inp, world, dt, sy, cy); return; }
			if (s.Stance == Stance.Diving) { StepDive(ref s, inp, world, dt, inp.Forward > 12, sy, cy); return; }

			// ---- tyrolienne : en glissade sur un câble, ou saisie / tremplin
			if (s.ZipCooldown > 0f) s.ZipCooldown = MathF.Max(0f, s.ZipCooldown - dt);
			if (s.Zip != 0) { StepZip(ref s, world, dt, jumpPressed); return; }
			if (s.ClimbCooldown > 0f) s.ClimbCooldown = MathF.Max(0f, s.ClimbCooldown - dt);
			if (s.Stance == Stance.Climbing) { StepClimb(ref s, dt); return; }
			if (interactPressed && s.ZipCooldown <= 0f && TryGrab(ref s, world, -1, sy, cy)) return;
			if (s.AssistLine != 0)
			{
				if (s.OnGround) s.AssistLine = 0;
				else if (TryGrab(ref s, world, s.AssistLine - 1, sy, cy)) return;
			}
			if (s.OnGround && world.PadAt(s.Pos, out var pad)) Launch(ref s, pad, world);
			if (world.TeleportAt(s.Pos, out var tp)) Teleport(ref s, tp, world);
			else if (world.RiftAt(s.Pos, s.Pos - s.Vel * dt, out var rift)) { EnterRift(ref s, rift, world); return; }
			if (s.OnGround && world.JumpPadAt(s.Pos, out var jp)) Jump(ref s, jp);

			// atterri après un lancer du grappin : l'élan est gardé un court instant (SlideTime négatif hors glissade), le temps d'enchaîner une glissade
			if (s.OnGround && s.Launched) { s.Launched = false; if (s.Stance != Stance.Sliding) s.SlideTime = -Sim.LandingSlideGrace; }
			float f = inp.Forward / 127f, r = inp.Strafe / 127f;
			// escalade : en l'air, saut maintenu et face à un rebord à portée de main
			if (!s.OnGround && (jumpHeld || s.WallT > 0f) && f > 0.3f && s.ClimbCooldown <= 0f && TryClimb(ref s, world, sy, cy)) return;
			Vec3 wish = new Vec3(-sy, 0, -cy) * f + new Vec3(cy, 0, -sy) * r;
			float wl = wish.Length();
			if (wl > 1f) wish = wish / wl;

			// ---- murs (comme Apex) : en l'air contre un mur, monter le long (face au mur en avançant), ou rebondir (saut juste au contact)
			if (s.OnGround) { s.WallUsed = false; s.WallClimbLeft = Sim.WallClimbTime; s.WallT = 0f; }
			else if (s.Stance != Stance.Sliding)
			{
				if (s.WallT > 0f) s.WallT = MathF.Max(0f, s.WallT - dt);
				bool touching = FindWall(s.Pos, world, out float nx, out float nz);
				if (touching) { s.WallT = Sim.WallWindow; s.WallNX = nx; s.WallNZ = nz; }
				if (jumpPressed && s.WallT > 0f && !s.WallUsed)
				{
					WallJump(ref s, wish);
				}
				else if (touching && !s.WallUsed && f > 0.5f && s.WallClimbLeft > 0f && s.Vel.Y > -3f && (-sy * nx - cy * nz) < -0.6f)
				{
					// face au mur en avançant : on grimpe le long, peu de temps ; un rebord à portée fait se hisser dessus (plus haut)
					s.WallClimbLeft = MathF.Max(0f, s.WallClimbLeft - dt);
					s.Stance = Stance.Standing;
					Integrate(ref s, Vec3.Zero, Sim.WallClimbSpeed, world, dt);
					return;
				}
			}

			Vec3 velH = new Vec3(s.Vel.X, 0, s.Vel.Z);
			if (s.SlideCooldown > 0f) s.SlideCooldown = MathF.Max(0f, s.SlideCooldown - dt);

			bool sliding = s.Stance == Stance.Sliding;
			bool slideJustStarted = false;

			if (sliding)
			{
				// glissade d'élan (sans sprint) : elle dure tant qu'on va plus vite qu'au sprint
				bool keep = crouchHeld && (sprintHeld || s.SlideSpeed > Sim.BaseSpeed * Sim.SprintMultiplier);
				if (!keep || !s.OnGround || jumpPressed)
				{
					EndSlide(ref s, crouchHeld);
					sliding = false;
					KeepMomentum(ref s, ref velH);
				}
			}
			// accroupi en sprint, ou accroupi tout court quand on va déjà plus vite qu'au sprint (atterrissage du grappin, tremplin…)
			// (il faut aller presque à la vitesse du sprint : une glissade finie ne se relance pas toute seule en restant accroupi)
			else if (crouchHeld && s.OnGround && velH.Length() > Sim.BaseSpeed * 1.25f && (sprintHeld || velH.Length() > Sim.BaseSpeed * Sim.SprintMultiplier + 0.5f))
			{
				Vec3 dir = wl > 0.1f ? wish.Normalized() : velH.Normalized();
				float speed = velH.Length();
				if (dir.LengthSquared() > 0f && speed > 1f)
				{
					s.Stance = Stance.Sliding;
					// Coup de vitesse (s'il est rechargé) : la moitié du gain multiplicatif est immédiate ; le reste arrive pendant la poussée.
					// Sinon (glissade enchaînée trop tôt, atterrissage accroupi) : on glisse avec la vitesse qu'on a.
					// Même calcul dans la prédiction et sur le serveur, sans nouveau message réseau.
					bool boost = s.SlideCooldown <= 0f;
					s.SlideSpeed = MathF.Min(boost ? speed * MathF.Sqrt(Sim.SlideStartMultiplier) : speed, Sim.SlideMaxSpeed);
					s.SlideTime = boost ? 0f : Sim.SlideBoostTime;
					if (boost) s.SlideCooldown = Sim.SlideCooldown;
					s.Carry = false;
					s.SlideDirX = dir.X;
					s.SlideDirZ = dir.Z;
					sliding = true;
					slideJustStarted = true;
				}
			}

			if (sliding)
			{
				var dir = new Vec3(s.SlideDirX, 0, s.SlideDirZ);
				if (!slideJustStarted)
				{
					float boostDt = Math.Clamp(Sim.SlideBoostTime - s.SlideTime, 0f, dt);
					s.SlideTime += dt;
					bool boosting = boostDt > 0f;
					// Un plancher/toit est horizontal, même si le terrain sous le bâtiment est en pente.
					bool onBox = world.GroundAt(s.Pos.X, s.Pos.Z, s.Pos.Y, Sim.StepHeight) > world.HeightAt(s.Pos.X, s.Pos.Z) + 0.01f;
					Vec3 n = onBox ? Vec3.Up : world.NormalAt(s.Pos.X, s.Pos.Z);
					float slope = MathF.Acos(Math.Clamp(n.Y, -1f, 1f));
					float accel = 0f;
					bool flat = slope < 0.05f;
					if (!flat)
					{
						Vec3 uphill = (Vec3.Up - n * n.Y).Normalized();
						float factor = slope / (MathF.PI / 2f);
						accel = uphill.Dot(dir) < 0f ? Sim.SlideDownAcceleration * factor : -Sim.SlideUpDeceleration * factor;
					}
					else if (!boosting) accel = -Sim.SlideFlatDeceleration;
					if (boosting)
					{
						// Complète le gain initial : au total x SlideStartMultiplier sur le plat.
						s.SlideSpeed *= MathF.Pow(Sim.SlideStartMultiplier, 0.5f * boostDt / Sim.SlideBoostTime);
						s.SlideSpeed += accel * dt;
						if (flat) s.SlideSpeed -= Sim.SlideFlatDeceleration * (dt - boostDt);
					}
					else s.SlideSpeed += accel * dt;
					s.SlideSpeed = Math.Clamp(s.SlideSpeed, 0f, Sim.SlideMaxSpeed);
				}
				velH = dir * s.SlideSpeed;
				if (s.SlideSpeed <= Sim.BaseSpeed)
				{
					// fin naturelle : on continue (accroupi ou debout) avec la vitesse qui reste, sans arrêt net
					EndSlide(ref s, crouchHeld);
					sliding = false;
				}
			}

			if (!sliding && s.AssistLine != 0 && !s.OnGround)
			{
				s.Stance = Stance.Standing;   // projeté par un tremplin : la trajectoire ne se corrige pas en l'air
			}
			else if (!sliding && s.Launched && !s.OnGround)
			{
				// lancé par le grappin : l'élan est gardé, on infléchit seulement la trajectoire
				s.Stance = Stance.Standing;
				float cur = velH.Length();
				var nv = velH + wish * (Legends.F("legend.tether.grappleAirControl") * dt);
				float cap = MathF.Max(cur, Sim.BaseSpeed * speedScale);
				float nl = nv.Length();
				velH = nl > cap ? nv * (cap / nl) : nv;
			}
			else if (!sliding)
			{
				s.Stance = crouchHeld && s.OnGround ? Stance.Crouching : Stance.Standing;
				bool sprinting = sprintHeld && s.Stance != Stance.Crouching && f >= 0.5f;
				float mod = s.Stance == Stance.Crouching ? Sim.CrouchMultiplier : (sprinting ? Sim.SprintMultiplier : 1f);
				float speed = Sim.BaseSpeed * mod * speedScale;
				float cur = velH.Length();
				if (s.Carry && (cur <= speed + 0.1f || (s.OnGround && wl < 0.1f))) s.Carry = false;     // élan épuisé, ou on lâche les touches au sol
				if (s.Carry)
				{
					if (!s.OnGround)
					{
						// en l'air : aucun frein ; les touches infléchissent la trajectoire sans dépasser la vitesse acquise
						var nv = velH + wish * (Sim.MomentumAirControl * dt);
						float nl = nv.Length();
						velH = nl > cur ? nv * (cur / nl) : nv;
					}
					else if (!jumpPressed)
					{
						// au sol : l'élan retombe peu à peu vers la vitesse de course ; la direction suit les touches
						var nv = velH + wish * (Sim.MomentumAirControl * 2f * dt);
						float nl = nv.Length();
						float target = MathF.Max(speed, cur - Sim.MomentumFriction * dt);
						velH = nl > 1e-4f ? nv * (target / nl) : velH;
					}
					// saut depuis le sol avec de l'élan (glissade, sortie de glissade) : la vitesse est gardée telle quelle
				}
				else
				{
				float accel = wish.Dot(velH) > 0f ? Sim.Acceleration : Sim.Deceleration;
				// fin du sprint (ou accroupi) en continuant d'avancer : on retombe vite à la vitesse de marche, sans traîner l'élan de la course
				if (s.OnGround && wish.Dot(velH) > 0f && velH.Length() > speed + 0.1f) accel = Sim.Deceleration * 2f;
				if (s.SlideTime < 0f && s.OnGround)
				{
					// juste posé après le grappin : l'élan ne retombe pas encore (on garde la vitesse au-delà de la course)
					s.SlideTime = MathF.Min(0f, s.SlideTime + dt);
					if (velH.Length() > speed) accel = 0f;
				}
				velH = Vec3.Lerp(velH, wish * speed, MathF.Min(1f, accel * dt));
				}
			}

			float vy = s.Vel.Y;
			if (jumpPressed && s.OnGround)
			{
				vy = Sim.JumpSpeed;
				s.OnGround = false;
			}
			else if (!s.OnGround)
			{
				vy -= Sim.Gravity * dt;
			}
			else
			{
				vy = 0f;
			}

			Integrate(ref s, velH, vy, world, dt);
		}

		// ------------------------------------------------------------------ arrivée : avion, chute libre, parachute

		/// <summary>Un vol : de <paramref name="from"/> à <paramref name="to"/> (même altitude), avec l'instant où l'avion entre sur la carte et celui où il en sort.</summary>
		public static PlayerState BeginFlight(Vec3 from, Vec3 to, float enter, float exit)
			=> new PlayerState { Pos = from, Stance = Stance.Plane, OnGround = false, PlaneFrom = from, PlaneTo = to, PlaneEnter = enter, PlaneExit = exit, FlightT = 0f };

		public static Vec3 PlaneDirection(in PlayerState s)
		{
			float dx = s.PlaneTo.X - s.PlaneFrom.X, dz = s.PlaneTo.Z - s.PlaneFrom.Z;
			float l = MathF.Sqrt(dx * dx + dz * dz);
			return l < 1e-4f ? new Vec3(0, 0, -1) : new Vec3(dx / l, 0, dz / l);
		}

		/// <summary>On saute quand l'avion est au-dessus de la carte ; à la sortie de la carte, tout le monde est éjecté.</summary>
		private static void StepPlane(ref PlayerState s, float dt, bool jumpPressed, IWorld world)
		{
			s.FlightT += dt;
			var dir = PlaneDirection(s);
			float along = MathF.Max(0f, s.FlightT) * Sim.PlaneSpeed;
			s.Pos = new Vec3(s.PlaneFrom.X + dir.X * along, s.PlaneFrom.Y, s.PlaneFrom.Z + dir.Z * along);
			s.Vel = new Vec3(dir.X * Sim.PlaneSpeed, 0f, dir.Z * Sim.PlaneSpeed);
			bool window = s.FlightT >= s.PlaneEnter;
			if ((jumpPressed && window) || s.FlightT >= s.PlaneExit)
			{
				s.Stance = Stance.Diving;
				s.Vel = new Vec3(dir.X * Sim.PlaneSpeed * 0.6f, -6f, dir.Z * Sim.PlaneSpeed * 0.6f);
			}
		}

		/// <summary>
		/// Pose de la chute (0 à 1) : 0 = à plat ventre, bras le long du corps (« avancer » relâché) ; à partir de 0,5 = « avancer » maintenu,
		/// bras tendus au-dessus de la tête, le corps couché à l'horizontale quand on regarde devant (0,5), tête la première quand on regarde le sol (1).
		/// </summary>
		public static float DiveAmount(float pitch, bool forwardHeld)
			=> forwardHeld ? 0.5f + 0.5f * DiveDown(pitch) : 0f;

		/// <summary>Part du regard vers le sol (0 = droit devant ou plus haut, 1 = vers le bas).</summary>
		public static float DiveDown(float pitch) => Math.Clamp(-pitch / 1.4f, 0f, 1f);

		/// <summary>
		/// Vitesses de chute et d'avancée : « avancer » relâché, à plat ventre, on descend lentement en planant ; maintenu, on accélère dans la
		/// direction du regard — droit devant on file loin vers l'avant, vers le sol on pique tête la première. La souris dirige dans tous les cas.
		/// </summary>
		public static void DiveSpeeds(bool forwardHeld, float down, out float fall, out float glide)
		{
			if (!forwardHeld) { fall = Sim.DiveFallMin; glide = Sim.DiveGlideMax; return; }
			fall = (Sim.DiveFallHeld + (Sim.DiveFallMax - Sim.DiveFallHeld) * down) * Sim.DiveSprintBoost;
			glide = Sim.DiveGlideHeld + (Sim.DiveGlideMin - Sim.DiveGlideHeld) * down;
		}

		/// <summary>Inclinaison montrée sur le corps (0 à 1) d'après le « pitch » que le serveur réplique pour un plongeur : voir <see cref="DivePitch"/>.</summary>
		public static float DivePose(float pitch) => Math.Clamp(-pitch / 1.4f, 0f, 1f);

		/// <summary>Le « pitch » répliqué d'un plongeur : l'inclinaison de son piqué, pour que tout le monde voie la même pose.</summary>
		public static float DivePitch(float dive) => -dive * 1.4f;

		/// <summary>Part de piqué d'après la vitesse de chute (pour montrer la pose sans connaître les commandes).</summary>
		public static float DiveFromFall(float verticalSpeed) => Math.Clamp((-verticalSpeed - Sim.DiveFallMin) / (Sim.DiveFallMax * Sim.DiveSprintBoost - Sim.DiveFallMin), 0f, 1f);

		/// <summary>Chute libre dirigée comme dans Apex : le regard donne la direction (avec ou sans « avancer ») ; « avancer » maintenu = on accélère
		/// vers où l'on regarde (devant : loin et vite, vers le sol : piqué), relâché = à plat ventre, on plane en descendant lentement. Pas de parachute : on se pose à la vitesse de la chute (freinée juste avant le sol).</summary>
		private static void StepDive(ref PlayerState s, in PlayerInput inp, IWorld world, float dt, bool plunge, float sy, float cy)
		{
			float f = inp.Forward / 127f, r = inp.Strafe / 127f;
			float terrain = world.HeightAt(s.Pos.X, s.Pos.Z);
			bool flare = s.Pos.Y - terrain < Sim.FlareHeight;
			DiveSpeeds(plunge, DiveDown(inp.Pitch), out float fall, out float glide);
			if (flare) fall = MathF.Min(fall, Sim.FlareFall);
						var fwd = new Vec3(-sy, 0, -cy);
			var right = new Vec3(cy, 0, -sy);
			Vec3 wish = fwd + right * (r * 0.7f);
			var want = wish.LengthSquared() > 1e-6f ? wish.Normalized() * glide : Vec3.Zero;
			Vec3 velH = Vec3.Lerp(new Vec3(s.Vel.X, 0, s.Vel.Z), want, MathF.Min(1f, Sim.DiveAccelH * dt));
			// au-dessus d'un relief interdit (montagnes), près du sommet : un vent repousse vers le praticable le plus proche (on ne peut pas s'y poser)
			if (world.Forbidden(s.Pos.X, s.Pos.Z) && s.Pos.Y - terrain < Sim.ForbiddenPushHeight && world.NearestAllowed(s.Pos.X, s.Pos.Z, out float ax, out float az))
			{
				var away = new Vec3(ax - s.Pos.X, 0, az - s.Pos.Z);
				float d = away.Length();
				if (d > 1e-3f) velH = away / d * MathF.Max(Sim.ForbiddenPushSpeed, velH.Length());
			}
			float vy = s.Vel.Y + ((-fall) - s.Vel.Y) * MathF.Min(1f, Sim.DiveAccelV * dt);

			Vec3 old = s.Pos;
			Vec3 np = new Vec3(old.X + velH.X * dt, old.Y + vy * dt, old.Z + velH.Z * dt);
			np = world.ResolveObstacles(np, Sim.Radius, Sim.HeightStanding, 0.05f);
			world.ClampToBounds(ref np);
			float ground = world.GroundAt(np.X, np.Z, old.Y, 0.2f);
			if (np.Y <= ground)
			{
				s.Pos = new Vec3(np.X, ground, np.Z);
				s.Vel = Vec3.Zero;
				s.Stance = Stance.Standing;
				s.OnGround = true;
				return;
			}
			s.Pos = np;
			s.Vel = new Vec3(velH.X, vy, velH.Z);
		}

		/// <summary>À terre : on rampe lentement (pas de saut, de glissade ni d'escalade) en attendant d'être relevé.</summary>
		private static void StepDowned(ref PlayerState s, in PlayerInput inp, IWorld world, float dt, float sy, float cy)
		{
			float f = inp.Forward / 127f, r = inp.Strafe / 127f;
			Vec3 wish = new Vec3(-sy, 0, -cy) * f + new Vec3(cy, 0, -sy) * r;
			if (wish.Length() > 1f) wish = wish.Normalized();
			Vec3 velH = Vec3.Lerp(new Vec3(s.Vel.X, 0, s.Vel.Z), wish * Sim.DownedSpeed, MathF.Min(1f, Sim.Acceleration * dt));
			s.Stance = Stance.Downed;
			float vy = s.OnGround ? 0f : s.Vel.Y - Sim.Gravity * dt;
			Integrate(ref s, velH, vy, world, dt);
		}

		/// <summary>Cherche un rebord devant le joueur : un dessus (boîte, toit, relief) entre ClimbMinRise et ClimbMaxRise au-dessus des pieds, juste après un mur.</summary>
		public static bool FindLedge(Vec3 pos, IWorld world, float sy, float cy, out Vec3 landing)
		{
			landing = default;
			float fx = -sy, fz = -cy;
			float low = pos.Y + Sim.ClimbMinRise, high = pos.Y + Sim.ClimbMaxRise;
			for (int i = 0; i < 3; i++)
			{
				float d = 0.5f + 0.25f * i;
				float x = pos.X + fx * d, z = pos.Z + fz * d;
				float top = world.GroundAt(x, z, pos.Y, Sim.ClimbMaxRise);
				if (top < low || top > high) continue;
				// on se pose un peu plus loin sur le dessus ; si le rebord est étroit, au bord
				float lx = pos.X + fx * (d + 0.35f), lz = pos.Z + fz * (d + 0.35f);
				float ltop = world.GroundAt(lx, lz, pos.Y, Sim.ClimbMaxRise);
				if (ltop < low || ltop > high || MathF.Abs(ltop - top) > 0.25f) { lx = x; lz = z; ltop = top; }
				var target = new Vec3(lx, ltop, lz);
				var fixedPos = world.ResolveObstacles(target, Sim.Radius, Sim.HeightStanding, Sim.StepHeight);
				float mx = fixedPos.X - target.X, mz = fixedPos.Z - target.Z;
				if (mx * mx + mz * mz > 0.3f * 0.3f) continue;     // pas la place de se tenir debout
				// on ne se hisse pas à travers un plafond : la colonne au-dessus de la tête, jusqu'au rebord, doit être libre
				// (sinon, sous le plancher d'un étage, un saut suffisait à le traverser)
				bool blocked = false;
				for (float py = pos.Y + 0.5f; py < ltop - 0.05f && !blocked; py += 0.4f)
				{
					var probe = new Vec3(pos.X, py, pos.Z);
					var moved = world.ResolveObstacles(probe, Sim.Radius * 0.9f, Sim.HeightStanding, 0f);
					float dx = moved.X - probe.X, dy = moved.Y - probe.Y, dz = moved.Z - probe.Z;
					if (dx * dx + dy * dy + dz * dz > 0.02f * 0.02f) blocked = true;
				}
				if (blocked) continue;
				// et pas à travers un mur posé sur le rebord (façade d'un étage) : le passage de la verticale du joueur jusqu'à l'arrivée,
				// à hauteur des genoux, du torse et de la tête, doit être libre
				float hx = fixedPos.X - pos.X, hz = fixedPos.Z - pos.Z, reach = MathF.Sqrt(hx * hx + hz * hz);
				if (reach > 0.01f)
				{
					var along = new Vec3(hx / reach, 0f, hz / reach);
					for (int h = 0; h < 3 && !blocked; h++)
					{
						var from = new Vec3(pos.X, ltop + 0.3f + 0.6f * h, pos.Z);
						if (world.Raycast(from, along, reach + Sim.Radius, out _)) blocked = true;
					}
				}
				if (blocked) continue;
				landing = new Vec3(fixedPos.X, ltop, fixedPos.Z);
				return true;
			}
			return false;
		}

		private static bool TryClimb(ref PlayerState s, IWorld world, float sy, float cy)
		{
			if (!FindLedge(s.Pos, world, sy, cy, out var landing)) return false;
			s.Stance = Stance.Climbing;
			s.ClimbT = 0f;
			s.ClimbFrom = s.Pos;
			s.ClimbTo = landing;
			s.OnGround = false;
			s.Vel = Vec3.Zero;
			s.SlideSpeed = 0f;
			return true;
		}

		/// <summary>Hissage : on monte le long du mur, puis on passe sur le rebord.</summary>
		private static void StepClimb(ref PlayerState s, float dt)
		{
			s.ClimbT += dt;
			float u = Math.Clamp(s.ClimbT / Sim.ClimbTime, 0f, 1f);
			Vec3 a = s.ClimbFrom, b = s.ClimbTo;
			Vec3 prev = s.Pos, np;
			if (u < Sim.ClimbRisePart)
			{
				float k = u / Sim.ClimbRisePart;
				k = k * k * (3f - 2f * k);
				np = new Vec3(a.X, a.Y + (b.Y - a.Y) * k, a.Z);
			}
			else
			{
				float k = (u - Sim.ClimbRisePart) / (1f - Sim.ClimbRisePart);
				k = k * k * (3f - 2f * k);
				np = new Vec3(a.X + (b.X - a.X) * k, b.Y, a.Z + (b.Z - a.Z) * k);
			}
			s.Pos = np;
			s.Vel = new Vec3((np.X - prev.X) / dt, (np.Y - prev.Y) / dt, (np.Z - prev.Z) / dt);
			if (u >= 1f)
			{
				s.Pos = b;
				s.Vel = Vec3.Zero;
				s.Stance = Stance.Standing;
				s.OnGround = true;
				s.ClimbCooldown = 0.25f;
			}
		}

		/// <summary>Saisit un câble à portée de main. Le sens est celui dans lequel regarde le joueur.</summary>
		private static bool TryGrab(ref PlayerState s, IWorld world, int onlyLine, float sy, float cy)
		{
			var hand = new Vec3(s.Pos.X, s.Pos.Y + Sim.ZipHoldHeight, s.Pos.Z);
			if (!world.FindZipline(hand, Sim.ZipGrabHorizontal, Sim.ZipGrabVertical, onlyLine, out int line, out float dist)) return false;
			world.ZipPointAt(line, dist, out var p, out var tangent, out _);
			float facing = tangent.X * -sy + tangent.Z * -cy;     // composante du regard le long du câble
			s.Zip = (ushort)(line + 1);
			s.ZipDist = dist;
			s.ZipDir = (sbyte)(facing >= 0f ? 1 : -1);
			s.ZipSpeed = MathF.Max(Sim.ZipStartSpeed, MathF.Min(Sim.ZipSpeed, new Vec3(s.Vel.X, 0, s.Vel.Z).Length()));
			s.AssistLine = 0;
			s.Stance = Stance.Zipping;
			s.OnGround = false;
			s.Pos = new Vec3(p.X, p.Y - Sim.ZipHoldHeight, p.Z);
			s.Vel = tangent * (s.ZipSpeed * s.ZipDir);
			return true;
		}

		private static void StepZip(ref PlayerState s, IWorld world, float dt, bool jumpPressed)
		{
			if (!world.ZipPointAt(s.Zip - 1, s.ZipDist, out var p, out var tangent, out float length)) { LeaveZip(ref s, Vec3.Zero, 0f); return; }
			if (jumpPressed)
			{
				// on saute du câble, un peu vers le haut : de quoi se retourner et reprendre un câble dans l'autre sens
				LeaveZip(ref s, tangent * (s.ZipDir * s.ZipSpeed * 0.25f), 5.2f);
				return;
			}
			s.ZipSpeed = MathF.Min(Sim.ZipSpeed, s.ZipSpeed + Sim.ZipAcceleration * dt);
			s.ZipDist += s.ZipDir * s.ZipSpeed * dt;
			if (s.ZipDist <= 0f || s.ZipDist >= length)
			{
				s.ZipDist = Math.Clamp(s.ZipDist, 0f, length);
				world.ZipPointAt(s.Zip - 1, s.ZipDist, out p, out tangent, out _);
				s.Pos = new Vec3(p.X, p.Y - Sim.ZipHoldHeight, p.Z);
				LeaveZip(ref s, tangent * (s.ZipDir * s.ZipSpeed * 0.6f), 1.5f);   // bout du câble : on est lâché en avant
				return;
			}
			world.ZipPointAt(s.Zip - 1, s.ZipDist, out p, out tangent, out _);
			s.Pos = new Vec3(p.X, p.Y - Sim.ZipHoldHeight, p.Z);
			s.Vel = tangent * (s.ZipDir * s.ZipSpeed);
		}

		private static void LeaveZip(ref PlayerState s, Vec3 horizontal, float up)
		{
			s.Zip = 0;
			s.Stance = Stance.Standing;
			s.OnGround = false;
			s.ZipCooldown = 0.3f;
			s.Vel = new Vec3(horizontal.X, up + horizontal.Y, horizontal.Z);
		}

		/// <summary>Tremplin : projette le joueur jusqu'à la main-hauteur du câble visé, sans toucher au sol entre-temps.</summary>
		private static void Launch(ref PlayerState s, LaunchPad pad, IWorld world)
		{
			if (!world.ZipPointAt(pad.Line, pad.Dist, out var target, out _, out _)) return;
			float T = Sim.ZipLaunchTime;
			float dx = target.X - s.Pos.X, dz = target.Z - s.Pos.Z;
			float dy = (target.Y - Sim.ZipHoldHeight) - s.Pos.Y;
			s.Vel = new Vec3(dx / T, (dy + 0.5f * Sim.Gravity * T * T) / T, dz / T);
			s.OnGround = false;
			s.AssistLine = (ushort)(pad.Line + 1);
			s.Stance = Stance.Standing;
		}

		/// <summary>Valeur de <see cref="PlayerState.AssistLine"/> pendant le vol d'un tremplin d'arène : aucun câble visé, mais pas de correction en l'air.</summary>
		public const ushort JumpFlight = 4095;

		/// <summary>Tremplin d'arène : vol en cloche jusqu'au point visé, sans correction en l'air (comme un tremplin de tyrolienne).</summary>
		private static void Jump(ref PlayerState s, JumpPad pad)
		{
			float T = MathF.Max(0.3f, pad.Time);
			float dx = pad.Target.X - s.Pos.X, dz = pad.Target.Z - s.Pos.Z, dy = pad.Target.Y - s.Pos.Y;
			s.Vel = new Vec3(dx / T, (dy + 0.5f * Sim.Gravity * T * T) / T, dz / T);
			s.OnGround = false;
			s.AssistLine = JumpFlight;
			s.Stance = Stance.Standing;
			s.SlideSpeed = 0f;
		}

		/// <summary>Téléporteur : on ressort à la sortie, tourné vers sa direction, avec sa vitesse horizontale (au moins un pas pour quitter la sortie).</summary>
		private static void Teleport(ref PlayerState s, Teleporter tp, IWorld world)
		{
			float speed = MathF.Max(Sim.BaseSpeed, new Vec3(s.Vel.X, 0, s.Vel.Z).Length());
			float sy = MathF.Sin(tp.Yaw), cy = MathF.Cos(tp.Yaw);
			float ground = world.GroundAt(tp.Dest.X, tp.Dest.Z, tp.Dest.Y + 0.4f, Sim.StepHeight);
			s.Pos = new Vec3(tp.Dest.X, MathF.Abs(ground - tp.Dest.Y) < 1.5f ? ground : tp.Dest.Y, tp.Dest.Z);
			s.Vel = new Vec3(-sy * speed, 0f, -cy * speed);
			s.OnGround = true;
			s.AssistLine = 0;
			if (s.Stance == Stance.Sliding) { s.SlideDirX = -sy; s.SlideDirZ = -cy; }
		}

		/// <summary>Entrée dans une faille : on fait le chemin dans le vide, à grande vitesse, jusqu'à l'autre bout (intouchable, sans tirer).</summary>
		private static void EnterRift(ref PlayerState s, Teleporter tp, IWorld world)
		{
			var route = tp.Rift != 0 ? world.RiftRoute(tp.Rift) : null;
			float dist = route != null ? RouteLength(route) + Vec3.Distance(route[tp.Reverse ? 0 : route.Length - 1], tp.Dest) : Vec3.Distance(s.Pos, tp.Dest);
			s.RiftId = route != null ? tp.Rift : (ushort)0;
			s.RiftBack = tp.Reverse;
			s.RiftFrom = s.Pos;
			s.RiftTo = tp.Dest;
			s.RiftYaw = tp.Yaw;
			s.RiftT = 0f;
			s.RiftDur = Math.Clamp(dist / MathF.Max(1f, Legends.F("legend.vesper.riftTravelSpeed")), 0.3f, 6f);
			s.Vel = Vec3.Zero;
			s.OnGround = false;
			if (s.Stance == Stance.Sliding) s.Stance = Stance.Standing;
		}

		private static void StepRiftTransit(ref PlayerState s, IWorld world, float dt)
		{
			s.RiftT += dt;
			float t = MathF.Min(1f, s.RiftT / s.RiftDur);
			var prev = s.Pos;
			var route = s.RiftId != 0 ? world.RiftRoute(s.RiftId) : null;
			if (route != null)
			{
				// le chemin exact qu'a fait Vesper en posant la faille (dans un sens ou dans l'autre), puis la sortie
				float total = RouteLength(route), exit = Vec3.Distance(route[s.RiftBack ? 0 : route.Length - 1], s.RiftTo), d = t * (total + exit);
				s.Pos = d <= total ? RoutePoint(route, s.RiftBack ? total - d : d)
					: Vec3.Lerp(route[s.RiftBack ? 0 : route.Length - 1], s.RiftTo, exit > 0.01f ? (d - total) / exit : 1f);
			}
			else
			{
				// un léger arc, comme un passage dans une autre dimension
				var p = Vec3.Lerp(s.RiftFrom, s.RiftTo, t);
				s.Pos = new Vec3(p.X, p.Y + MathF.Sin(t * MathF.PI) * 0.6f, p.Z);
			}
			s.Vel = dt > 0f ? (s.Pos - prev) / dt : Vec3.Zero;
			s.OnGround = false;
			if (t < 1f) return;
			s.RiftDur = 0f; s.RiftT = 0f;
			Teleport(ref s, new Teleporter { Pos = s.RiftFrom, Dest = s.RiftTo, Yaw = s.RiftYaw, Radius = 1f }, world);
		}

		private static float RouteLength(Vec3[] r)
		{
			float l = 0f;
			for (int i = 1; i < r.Length; i++) l += Vec3.Distance(r[i - 1], r[i]);
			return l;
		}

		/// <summary>Point à <paramref name="d"/> mètres du début du chemin.</summary>
		private static Vec3 RoutePoint(Vec3[] r, float d)
		{
			for (int i = 1; i < r.Length; i++)
			{
				float seg = Vec3.Distance(r[i - 1], r[i]);
				if (d <= seg || i == r.Length - 1) return Vec3.Lerp(r[i - 1], r[i], seg > 1e-4f ? Math.Clamp(d / seg, 0f, 1f) : 1f);
				d -= seg;
			}
			return r[r.Length - 1];
		}

		private static void EndSlide(ref PlayerState s, bool crouchHeld)
		{
			s.Stance = crouchHeld ? Stance.Crouching : Stance.Standing;
			s.SlideSpeed = 0f;
			s.Carry = true;      // l'élan de la glissade est gardé (voir KeepMomentum et le déplacement)
		}

		/// <summary>Sortie de glissade (debout ou en sautant) : on garde la vitesse acquise, plus le bonus réglable.</summary>
		private static void KeepMomentum(ref PlayerState s, ref Vec3 velH)
		{
			float l = velH.Length();
			if (l > 1e-4f && Sim.SlideExitBonus > 0f) velH = velH * ((l + Sim.SlideExitBonus) / l);
		}

		/// <summary>Mur contre lequel on se trouve (boîte ou volume d'obstacle) : sa normale horizontale, vers l'extérieur.</summary>
		public static bool FindWall(Vec3 pos, IWorld world, out float nx, out float nz)
		{
			nx = nz = 0f;
			var probe = new Vec3(pos.X, pos.Y + 0.3f, pos.Z);
			var moved = world.ResolveObstacles(probe, Sim.Radius + 0.2f, Sim.HeightStanding - 0.5f, 0f);
			float dx = moved.X - probe.X, dz = moved.Z - probe.Z;
			float l = MathF.Sqrt(dx * dx + dz * dz);
			if (l < 0.02f) return false;
			nx = dx / l; nz = dz / l;
			return true;
		}

		/// <summary>Rebond sur le mur touché : on s'en écarte, en gardant l'essentiel de la vitesse le long du mur ; les touches orientent le départ.</summary>
		private static void WallJump(ref PlayerState s, Vec3 wish)
		{
			var n = new Vec3(s.WallNX, 0f, s.WallNZ);
			var vh = new Vec3(s.Vel.X, 0f, s.Vel.Z);
			float speed = vh.Length();
			float into = vh.Dot(n);
			var along = into < 0f ? vh - n * into : vh;          // on ne garde pas ce qui va dans le mur
			var outV = along * Sim.WallKeep + n * Sim.WallPush + wish * 2f;
			float ol = outV.Length();
			float want = MathF.Max(speed * Sim.WallKeep, Sim.WallPush);
			if (ol > 1e-4f && ol < want) outV = outV * (want / ol);
			s.Vel = new Vec3(outV.X, Sim.WallJumpSpeed, outV.Z);
			s.WallUsed = true;
			s.WallT = 0f;
			s.Carry = true;
			s.Stance = Stance.Standing;
		}

		internal static void Integrate(ref PlayerState s, Vec3 velH, float vy, IWorld world, float dt)
		{
			Vec3 old = s.Pos;
			float height = Sim.HeightFor(s.Stance);
			Vec3 np = new Vec3(old.X + velH.X * dt, old.Y, old.Z + velH.Z * dt);
			np = world.ResolveObstacles(np, Sim.Radius, height, Sim.StepHeight);
			world.ClampToBounds(ref np);
			float ground = world.GroundAt(np.X, np.Z, old.Y, Sim.StepHeight);
			bool onBox = ground > world.HeightAt(np.X, np.Z) + 0.01f;     // sur un sol, une marche ou un toit : pas de limite de pente
			// relief interdit (montagnes) : un mur invisible au pied, à pied comme en sautant ; qui s'y trouve déjà peut en sortir
			if (!onBox && (np.X != old.X || np.Z != old.Z) && world.ForbiddenCore(np.X, np.Z) && !world.ForbiddenCore(old.X, old.Z))
			{
				// on glisse le long du mur sur un seul axe si c'est possible, sinon on reste en place
				if (!world.ForbiddenCore(np.X, old.Z)) { np.Z = old.Z; velH = new Vec3(velH.X, 0f, 0f); }
				else if (!world.ForbiddenCore(old.X, np.Z)) { np.X = old.X; velH = new Vec3(0f, 0f, velH.Z); }
				else { np.X = old.X; np.Z = old.Z; velH = Vec3.Zero; }
				np = world.ResolveObstacles(np, Sim.Radius, height, Sim.StepHeight);
				ground = world.GroundAt(np.X, np.Z, old.Y, Sim.StepHeight);
				onBox = ground > world.HeightAt(np.X, np.Z) + 0.01f;
				if (!onBox && world.ForbiddenCore(np.X, np.Z)) { np.X = old.X; np.Z = old.Z; velH = Vec3.Zero; ground = world.GroundAt(old.X, old.Z, old.Y, Sim.StepHeight); onBox = ground > world.HeightAt(old.X, old.Z) + 0.01f; }
			}

			if (s.OnGround)
			{
				float dh = ground - old.Y;
				float dx = np.X - old.X, dz = np.Z - old.Z;
				float hd = MathF.Sqrt(dx * dx + dz * dz);
				if (!onBox && hd > 1e-5f && dh / hd > Sim.MaxSlopeTan)
				{
					// pente trop raide : on reste en place
					np.X = old.X;
					np.Z = old.Z;
					ground = world.GroundAt(old.X, old.Z, old.Y, Sim.StepHeight);
					velH = Vec3.Zero;
				}
				if (ground >= old.Y - Sim.SnapDistance)
					np.Y = ground;
				else
				{
					// bord d'un à-pic : on tombe
					s.OnGround = false;
					np.Y = old.Y;
				}
				vy = 0f;
			}
			else
			{
				np.Y = old.Y + vy * dt;
				// en l'air contre une pente trop raide : on ne rentre pas dans le relief (sinon, en sautant sans arrêt, on se hisse sur une montagne)
				if (!onBox)
				{
					float dx = np.X - old.X, dz = np.Z - old.Z;
					float hd = MathF.Sqrt(dx * dx + dz * dz);
					float terrain = world.HeightAt(np.X, np.Z);
					if (hd > 1e-5f && terrain > np.Y && (terrain - world.HeightAt(old.X, old.Z)) / hd > Sim.MaxSlopeTan)
					{
						np.X = old.X;
						np.Z = old.Z;
						ground = world.GroundAt(old.X, old.Z, old.Y, Sim.StepHeight);
						velH = Vec3.Zero;
					}
				}
				if (vy > 0f)
				{
					// plafond : si le haut du corps (au-dessus de 0,6 m, donc sans les marches basses) entre dans une boîte, la tête cogne et la montée s'arrête.
					// Sans cela le moteur éjecte le joueur de côté hors d'une dalle d'étage, ce qui permettait de se hisser dessus.
					var head = new Vec3(np.X, np.Y + 0.6f, np.Z);
					var chk = world.ResolveObstacles(head, Sim.Radius, MathF.Max(0.1f, height - 0.6f), 0f);
					if (chk.X != head.X || chk.Z != head.Z) { np.Y = old.Y; vy = 0f; }
				}
				if (np.Y <= ground && vy <= 0f)
				{
					np.Y = ground;
					vy = 0f;
					s.OnGround = true;
				}
			}

			s.Pos = np;
			s.Vel = new Vec3(velH.X, vy, velH.Z);
		}

		/// <summary>Place un joueur au sol à une position donnée.</summary>
		public static PlayerState Spawn(Vec3 pos, IWorld world)
		{
			var s = new PlayerState { Pos = new Vec3(pos.X, world.GroundAt(pos.X, pos.Z, pos.Y, Sim.StepHeight), pos.Z), OnGround = true };
			return s;
		}
	}
}
