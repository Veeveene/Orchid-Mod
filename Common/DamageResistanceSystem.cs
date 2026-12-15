using log4net;
using OrchidMod.Common.ModObjects;
using System;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.ModLoader;

namespace OrchidMod
{
	//Code based on https://gist.github.com/direwolf420/ecaa64d1704c7dcbe3470782574e9453
	public partial class OrchidMod
	{
		//This line below cannot be changed in any way, it is part of the contract. It has to reside in your Mod class
		public Mod DamageResistanceSystemOrchestrator { get; private set; }

		public readonly Dictionary<string, Func<Player, StatModifier>> RegisteredDamageResistanceProviders = [];
		public readonly Dictionary<string, Func<Player, bool>> RegisteredDamageResistanceDisableFlags = [];

		private void DamageResistanceSystem_Load()
		{
			DamageResistanceSystemOrchestrator = this;
		}

		private void DamageResistanceSystem_PostSetupContent()
		{
			LoadDamageResistanceSystem(player => player.GetModPlayer<OrchidPlayer>().OrchidDamageResistance);

			DamageResistanceSystemOrchestrator.Call("RegisterDamageResistanceDisableFlag", (Func<Player, bool>)(player => player.GetModPlayer<OrchidPlayer>().DamageResistanceDisable), Name);
		}

		//You can implement these mod calls however you want, but you need to follow this spec:
		//RegisterDamageResistanceProvider:
		//  arg0: string "RegisterDamageResistanceProvider"
		//  arg1: Func<Player, StatModifier> provider
		//  arg2: string internalModName
		//  return: bool, true if successful, false otherwise
		//RegisterDamageResistanceDisableFlag:
		//  arg0: string "RegisterDamageResistanceDisableFlag"
		//  arg1: Func<Player, bool> disableFlag
		//  arg2: string internalModName
		//  return: bool, true if successful, false otherwise
		//GetTotalDamageResistance:
		//  arg0: string "GetTotalDamageResistance"
		//  arg1: Player targetPlayer
		//  arg2: string internalModName
		//  return: StatModifier
		//GetDamageResistanceDisableFlag:
		//  arg0: string "GetDamageResistanceDisableFlag"
		//  arg1: Player targetPlayer
		//  return: bool
		private object DamageResistanceSystem_Call(params object[] args)
		{
			var mod = this;
			ILog logger = mod.Logger;

			if (args.Length <= 0 || args[0] is not string method)
			{
				logger.Error("CALL ERROR: NO METHOD NAME! First parameter MUST be a method name!");
				return null;
			}

			if (method == "RegisterDamageResistanceProvider")
			{
				if (args.Length <= 2)
				{
					logger.Error($"CALL ERROR on {method}: Three parameters must be passed");
					return false;
				}
				if (args[1] is not Func<Player, StatModifier> damageResistanceProvider)
				{
					logger.Error($"CALL ERROR on {method}: Second parameter must be a Func<Player, StatModifier>");
					return false;
				}
				if (args[2] is not string modName)
				{
					logger.Error($"CALL ERROR on {method}: Third parameter must be a String");
					return false;
				}

				return RegisteredDamageResistanceProviders.TryAdd(modName, damageResistanceProvider);
			}
			else if (method == "RegisterDamageResistanceDisableFlag")
			{
				if (args.Length <= 2)
				{
					logger.Error($"CALL ERROR on {method}: Three parameters must be passed");
					return false;
				}
				if (args[1] is not Func<Player, bool> damageResistanceDisableFlag)
				{
					logger.Error($"CALL ERROR on {method}: Second parameter must be a Func<Player, bool>");
					return false;
				}
				if (args[2] is not string modName)
				{
					logger.Error($"CALL ERROR on {method}: Third parameter must be a String");
					return false;
				}

				return RegisteredDamageResistanceDisableFlags.TryAdd(modName, damageResistanceDisableFlag);
			}
			else if (method == "GetTotalDamageResistance")
			{
				if (args.Length <= 1 || args[1] is not Player targetPlayer)
				{
					logger.Error($"CALL ERROR on {method}: Second parameter must be a Player");
					return false;
				}

				if (args.Length == 3 && args[2] is string modName && !string.IsNullOrEmpty(modName))
				{
					return GetTotalDamageResistance(this, targetPlayer, modName);
				}

				return GetTotalDamageResistance(this, targetPlayer);
			}
			else if (method == "GetDamageResistanceDisableFlag")
			{
				if (args.Length <= 1 || args[1] is not Player targetPlayer)
				{
					logger.Error($"CALL ERROR on {method}: Second parameter must be a Player");
					return false;
				}

				return GetDamageResistanceDisableFlag(mod, targetPlayer);
			}

			return null;
		}

		private void LoadDamageResistanceSystem(Func<Player, StatModifier> provider)
		{
			foreach (Mod mod in ModLoader.Mods)
			{
				if (mod == this)
				{
					mod.Logger.Info($"{mod.Name} is {nameof(DamageResistanceSystemOrchestrator)}");
					break;
				}

				const BindingFlags bindingFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
				PropertyInfo property = mod.GetType().GetProperty(nameof(DamageResistanceSystemOrchestrator), bindingFlags);
				if (property == null) continue;
				if (property.GetValue(mod) is not Mod modProperty) continue;

				DamageResistanceSystemOrchestrator = modProperty;
				break;
			}

			if (DamageResistanceSystemOrchestrator == null)
			{
				throw new NullReferenceException($"{nameof(DamageResistanceSystemOrchestrator)} was not assigned, check your constructor/Load code");
			}

			DamageResistanceSystemOrchestrator.Call("RegisterDamageResistanceProvider", provider, Name);
		}

		//This method is to be called in ModPlayer.ModifyHurt
		public void ApplyDamageResistance(Mod mod, Player player, ref StatModifier damageTaken)
		{
			if (mod != DamageResistanceSystemOrchestrator) return;

			float damageResistance = GetTotalDamageResistanceValue(mod, player);
			damageTaken /= damageResistance;
		}

		//If any flag returns true, return true
		public bool GetDamageResistanceDisableFlag(Mod mod, Player player)
		{
			if (mod != DamageResistanceSystemOrchestrator)
			{
				return (bool)DamageResistanceSystemOrchestrator.Call("GetDamageResistanceDisableFlag", player);
			}

			foreach (var disableFlag in RegisteredDamageResistanceDisableFlags.Values)
			{
				if (disableFlag(player)) return true;
			}

			return false;
		}

		public StatModifier GetTotalDamageResistance(Mod mod, Player player)
		{
			if (mod != DamageResistanceSystemOrchestrator)
			{
				return (StatModifier)DamageResistanceSystemOrchestrator.Call("GetTotalDamageResistance", player);
			}

			StatModifier total = StatModifier.Default;
			foreach (var provider in RegisteredDamageResistanceProviders.Values)
			{
				total = total.CombineWith(provider(player));
			}
			return total;
		}

		public StatModifier GetTotalDamageResistance(Mod mod, Player player, string modName)
		{
			if (mod != DamageResistanceSystemOrchestrator)
			{
				return (StatModifier)DamageResistanceSystemOrchestrator.Call("GetTotalDamageResistance", player, modName);
			}

			return RegisteredDamageResistanceProviders.TryGetValue(modName, out var provider)
				? provider(player)
				: StatModifier.Default;
		}

		public float GetTotalDamageResistanceValue(Mod mod, Player player)
		{
			if (GetDamageResistanceDisableFlag(mod, player)) return 1f;

			return GetTotalDamageResistanceValue(GetTotalDamageResistance(mod, player));
		}

		public float GetTotalDamageResistanceValue(Mod mod, Player player, string modName)
		{
			if (GetDamageResistanceDisableFlag(mod, player)) return 1f;

			return GetTotalDamageResistanceValue(GetTotalDamageResistance(mod, player, modName));
		}

		private float GetTotalDamageResistanceValue(StatModifier damageResistance)
		{
			float appliedDamageResistance = damageResistance.ApplyTo(1f);
			return appliedDamageResistance <= 0f ? 1f : appliedDamageResistance; // clamps *= 0f --> 1f (negate damage resistance)
		}
	}
}
