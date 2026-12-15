using OrchidMod.Content.Alchemist;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using OrchidMod.Utilities;
using OrchidMod.Common;
using System;
using Terraria.ModLoader.Core;
using System.Reflection;
using OrchidMod.Common.Attributes;
using OrchidMod.Common.Global.NPCs;
using Microsoft.Xna.Framework.Graphics;
using Terraria.Graphics.Shaders;
using OrchidMod.Content.Shapeshifter;
using Terraria.ModLoader.IO;
using OrchidMod.Content.Guardian;
using Terraria.Audio;

namespace OrchidMod
{
	public partial class OrchidMod : Mod
	{
		public static OrchidMod Instance { get; private set; }
		public static Mod ThoriumMod { get; private set; }
		public static Mod BetterCaves { get; private set; }
		public static Mod Consolaria { get; private set; }
		
		public static OrchidClientConfig OrchidClientConfig { get; private set; }
		
		public static OrchidServerConfig OrchidServerConfig { get; private set; }

		public static List<AlchemistHiddenReactionRecipe> AlchemistReactionRecipes;

		public OrchidMod()
		{
			Instance = this;
			ContentAutoloadingEnabled = false;
		}

		public void LoadContent()
		{
			LoaderUtils.ForEachAndAggregateExceptions((
				from t in AssemblyManager.GetLoadableTypes(Code)
				where !t.IsAbstract && !t.ContainsGenericParameters
				where t.IsAssignableTo(typeof(ILoadable))
				where t.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) != null
				where AutoloadAttribute.GetValue(t).NeedsAutoloading
				select t).OrderBy((Type type) => type.FullName, StringComparer.InvariantCulture), delegate (Type t)
				{
					var instance = (ILoadable)Activator.CreateInstance(t, true);

					if (ModContent.GetInstance<OrchidServerConfig>().LoadCrossmodContentWithoutRequiredMods)
					{
						AddContent(instance);
						return;
					}

					var atr = t.GetCustomAttribute<CrossmodContentAttribute>();

					if (atr is null)
					{
						AddContent(instance);
						return;
					}

					var hasAllMods = true;

					foreach (var mod in atr.Mods)
					{
						hasAllMods &= ModLoader.HasMod(mod);
					}

					if (hasAllMods)
					{
						AddContent(instance);
						return;
					}
				}
			);
		}

		public void LoadShaders()
		{
			GameShaders.Misc["OrchidMod:HorizonGlow"] = new MiscShaderData(Assets.Request<Effect>("Assets/Effects/HorizonGlow"), "HorizonShaderPass");
		}

		public override void Load()
		{
			LoadContent();
			LoadShaders();

			DamageResistanceSystem_Load();

			ThoriumMod = OrchidUtils.GetModWithPossibleNull("ThoriumMod");
			BetterCaves = OrchidUtils.GetModWithPossibleNull("VervCaves");
			Consolaria = OrchidUtils.GetModWithPossibleNull("Consolaria");

			AlchemistReactionRecipes = AlchemistHiddenReactionHelper.ListReactions();
			
			OrchidClientConfig = ModContent.GetInstance<OrchidClientConfig>();
			OrchidServerConfig = ModContent.GetInstance<OrchidServerConfig>();
		}

		public override void Unload()
		{
			AlchemistReactionRecipes = null;

			OrchidServerConfig = null;
			OrchidClientConfig = null;
			
			ThoriumMod = null;
			BetterCaves = null;
			Instance = null;
		}

		public override void PostSetupContent()
		{
			foreach (var type in Code.GetTypes())
			{
				if (!type.GetInterfaces().Contains(typeof(IPostSetupContent))) continue;

				var instance = (IPostSetupContent)Activator.CreateInstance(type, null);
				instance.PostSetupContent(this);
			}

			DamageResistanceSystem_PostSetupContent();

			ThoriumModCalls();
			//BossChecklistCalls();
			CensusModCalls();
			ColoredDamageTypeModCalls();
			RecipeBrowserModCalls();
			// WikiThisModCalls();
		}

		public override void HandlePacket(BinaryReader reader, int whoAmI)
		{
			OrchidModMessageType msgType = (OrchidModMessageType)reader.ReadByte();
			byte playernumber;
			switch (msgType)
			{
				case OrchidModMessageType.ORCHIDPLAYERSYNCPLAYERGAMBLER:
					playernumber = reader.ReadByte();
					OrchidGambler modPlayerGambler = Main.player[playernumber].GetModPlayer<OrchidGambler>();
					bool cardInDeck = reader.ReadBoolean();
					modPlayerGambler.gamblerHasCardInDeck = cardInDeck;
					break;

				case OrchidModMessageType.GAMBLERCARDINDECKCHANGED:
					playernumber = reader.ReadByte();
					modPlayerGambler = Main.player[playernumber].GetModPlayer<OrchidGambler>();
					cardInDeck = reader.ReadBoolean();
					modPlayerGambler.gamblerHasCardInDeck = cardInDeck;
					if (Main.netMode == NetmodeID.Server)
					{
						var packet = GetPacket();
						packet.Write((byte)OrchidModMessageType.GAMBLERCARDINDECKCHANGED);
						packet.Write(playernumber);
						packet.Write(modPlayerGambler.gamblerHasCardInDeck);
						packet.Send(-1, playernumber);
					}
					break;

				case OrchidModMessageType.SYNCONKILLNPC:
					NPC npcKilled = Main.npc[reader.ReadInt32()];
					npcKilled.GetGlobalNPC<ShapeshifterGlobalNPC>().OnKillShapeshifterGlobalNPC(npcKilled);
					break;

				case OrchidModMessageType.SHAPESHIFTERAPPLYBLEEDTONPC:
					NPC npc = Main.npc[reader.ReadInt32()];
					ShapeshifterGlobalNPC globalNPCShifter = npc.GetGlobalNPC<ShapeshifterGlobalNPC>();
					int bleedowner = reader.ReadInt32();
					int potency = reader.ReadInt32();
					int maxStacks = reader.ReadInt32();
					int timer = reader.ReadInt32();
					bool generalBleed = reader.ReadBoolean();

					globalNPCShifter.ApplyBleed(bleedowner, timer, potency, maxStacks, generalBleed);

					if (Main.netMode == NetmodeID.Server)
					{
						var packet = GetPacket();
						packet.Write((byte)OrchidModMessageType.SHAPESHIFTERAPPLYBLEEDTONPC);
						packet.Write(npc.whoAmI);
						packet.Write(bleedowner);
						packet.Write(potency);
						packet.Write(maxStacks);
						packet.Write(timer);
						packet.Write(generalBleed);
						packet.Send();
					}

					break;

				case OrchidModMessageType.SHAPESHIFTERHOOKDASH:
					byte whoamI = reader.ReadByte();
					Main.player[whoamI].GetModPlayer<OrchidShapeshifter>().ShapeshifterHookDashSync = true;

					if (Main.netMode == NetmodeID.Server)
					{
						var packet = GetPacket();
						packet.Write((byte)OrchidModMessageType.SHAPESHIFTERHOOKDASH);
						packet.Write(whoamI);
						packet.Send(ignoreClient: whoAmI);
					}

					break;

				case OrchidModMessageType.GUARDIANKATARAPPLYBLEEDTONPC:
					npc = Main.npc[reader.ReadInt32()];
					GuardianGlobalNPC globalNPCGuardian = npc.GetGlobalNPC<GuardianGlobalNPC>();
					int bleedAmount = reader.ReadInt32();
					globalNPCGuardian.KatarBleed += bleedAmount;
					SoundEngine.PlaySound(SoundID.NPCHit18.WithPitchOffset(Main.rand.NextFloat(0.2f, 0.5f)), npc.Center);

					if (Main.netMode == NetmodeID.Server)
					{
						var packet = GetPacket();
						packet.Write((byte)OrchidModMessageType.GUARDIANKATARAPPLYBLEEDTONPC);
						packet.Write(npc.whoAmI);
						packet.Write(bleedAmount);
						packet.Send();
					}

					break;

				case OrchidModMessageType.NPCHITBYCLASS: // Received by the server when a player damages a NPC for the first time with a orchid damage class
					OrchidGlobalNPC globalNPC = Main.npc[reader.ReadByte()].GetGlobalNPC<OrchidGlobalNPC>();
					switch (reader.ReadByte())
					{
						default:
							globalNPC.AlchemistHit = true;
							break;
						case 1:
							globalNPC.GamblerHit = true;
							break;
						case 2:
							globalNPC.GuardianHit = true;
							break;
						case 3:
							globalNPC.ShamanHit = true;
							break;
						case 4:
							globalNPC.ShapeshifterHit = true;
							break;
					}
					break;

				case OrchidModMessageType.GUARDIANSYNCCHARGE:
					OrchidGuardian guardian = Main.player[reader.ReadInt32()].GetModPlayer<OrchidGuardian>();
					guardian.GuardianItemCharge = reader.ReadSingle();

					if (Main.netMode == NetmodeID.Server)
					{
						var packet = GetPacket();
						packet.Write((byte)OrchidModMessageType.GUARDIANSYNCCHARGE);
						packet.Write(guardian.Player.whoAmI);
						packet.Write(guardian.GuardianItemCharge);
						packet.Send(ignoreClient: guardian.Player.whoAmI);
					}

					break;

				default:
					Logger.WarnFormat("OrchidMod: Unknown Message type: {0}", msgType);
					break;
			}
		}

		public override object Call(params object[] args)
		{
			var damageResistanceSystemCalls = DamageResistanceSystem_Call(args);
			if (damageResistanceSystemCalls != null)
			{
				return damageResistanceSystemCalls;
			}

			//Other calls here

			return null;
		}
	}
}
