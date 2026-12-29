using System;
using System.Collections;
using System.Reflection;
using RimWorld;
using Verse;

namespace ConveyorBelts
{
    /// <summary>
    /// Soft-compatibility adapter for Combat Extended's CompAmmoUser (CE turrets and autoloaders). Uses reflection so
    /// the mod has no hard dependency on Combat Extended. Only accepts items matching the machine's SelectedAmmo, and
    /// unloads any differing loaded ammo before loading (matching CE's JobDriver_ReloadTurret / ReloadAutoLoader).
    /// </summary>
    public class CEAmmoAdapter : IPushAdapter
    {
        static bool initialized;
        static bool available;

        static Type compAmmoType;
        static Type turretCeType;
        static Type autoloaderType;
        static Type ammoDefType;

        static PropertyInfo useAmmoProp;
        static PropertyInfo hasMagazineProp;
        static PropertyInfo selectedAmmoProp;
        static PropertyInfo currentAmmoProp;
        static PropertyInfo curMagCountProp;
        static PropertyInfo missingProp;
        static PropertyInfo propsProp;
        static FieldInfo reloadOneAtATimeField;
        static MethodInfo tryUnloadMethod;
        static MethodInfo loadAmmoMethod;
        static FieldInfo ammoCountField;

        static PropertyInfo turretCompAmmoProp;
        static FieldInfo turretIsReloadingField;

        static FieldInfo autoloaderCompAmmoField;
        static FieldInfo autoloaderIsReloadingField;
        static MethodInfo autoloaderDropAmmoMethod;

        static FieldInfo regEnabledField;
        static FieldInfo regGetAmmoDictField;
        static FieldInfo regGetGunDictField;
        static MethodInfo regGetAmmoMethod;
        static MethodInfo regGetReloadingMethod;

        static bool EnsureInit()
        {
            if (initialized) return available;
            initialized = true;

            compAmmoType = GenTypes.GetTypeInAnyAssembly("CombatExtended.CompAmmoUser");
            if (compAmmoType == null) return false;

            turretCeType = GenTypes.GetTypeInAnyAssembly("CombatExtended.Building_TurretGunCE");
            autoloaderType = GenTypes.GetTypeInAnyAssembly("CombatExtended.Building_AutoloaderCE");
            ammoDefType = GenTypes.GetTypeInAnyAssembly("CombatExtended.AmmoDef");
            var registryType = GenTypes.GetTypeInAnyAssembly("CombatExtended.Compatibility.TurretRegistry");

            useAmmoProp = compAmmoType.GetProperty("UseAmmo");
            hasMagazineProp = compAmmoType.GetProperty("HasMagazine");
            selectedAmmoProp = compAmmoType.GetProperty("SelectedAmmo");
            currentAmmoProp = compAmmoType.GetProperty("CurrentAmmo");
            curMagCountProp = compAmmoType.GetProperty("CurMagCount");
            missingProp = compAmmoType.GetProperty("MissingToFullMagazine");
            propsProp = compAmmoType.GetProperty("Props");
            reloadOneAtATimeField = propsProp?.PropertyType.GetField("reloadOneAtATime");
            tryUnloadMethod = compAmmoType.GetMethod("TryUnload", new[] { typeof(Thing).MakeByRefType(), typeof(bool) });
            loadAmmoMethod = compAmmoType.GetMethod("LoadAmmo", new[] { typeof(Thing), typeof(bool) });
            ammoCountField = ammoDefType?.GetField("ammoCount");

            turretCompAmmoProp = turretCeType?.GetProperty("CompAmmo");
            turretIsReloadingField = turretCeType?.GetField("isReloading");

            autoloaderCompAmmoField = autoloaderType?.GetField("CompAmmoUser");
            autoloaderIsReloadingField = autoloaderType?.GetField("isReloading");
            autoloaderDropAmmoMethod = autoloaderType?.GetMethod("DropAmmo", new[] { typeof(bool) });

            if (registryType != null)
            {
                const BindingFlags NonPubStatic = BindingFlags.NonPublic | BindingFlags.Static;
                regEnabledField = registryType.GetField("enabled", NonPubStatic);
                regGetAmmoDictField = registryType.GetField("getAmmo", NonPubStatic);
                regGetGunDictField = registryType.GetField("getGun", NonPubStatic);
                regGetAmmoMethod = registryType.GetMethod("GetAmmo", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Building_Turret) }, null);
                regGetReloadingMethod = registryType.GetMethod("GetReloading", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Building_Turret) }, null);
            }

            available = useAmmoProp != null && hasMagazineProp != null && selectedAmmoProp != null &&
                        currentAmmoProp != null && curMagCountProp != null && missingProp != null &&
                        loadAmmoMethod != null && (turretCompAmmoProp != null || autoloaderCompAmmoField != null);
            return available;
        }

        static object GetCompAmmo(Thing target, out bool isAutoloader, out bool isReloading)
        {
            isAutoloader = false;
            isReloading = false;
            if (target == null || !target.Spawned || target.Destroyed || !EnsureInit()) return null;

            if (turretCeType != null && turretCeType.IsInstanceOfType(target))
            {
                isReloading = turretIsReloadingField != null && (bool)turretIsReloadingField.GetValue(target);
                return turretCompAmmoProp?.GetValue(target);
            }
            if (autoloaderType != null && autoloaderType.IsInstanceOfType(target))
            {
                isAutoloader = true;
                isReloading = autoloaderIsReloadingField != null && (bool)autoloaderIsReloadingField.GetValue(target);
                return autoloaderCompAmmoField?.GetValue(target);
            }
            if (target is Building_Turret && IsRegisteredTurret(target.GetType()))
            {
                isReloading = regGetReloadingMethod != null && (bool)regGetReloadingMethod.Invoke(null, new object[] { target });
                return regGetAmmoMethod?.Invoke(null, new object[] { target });
            }
            return null;
        }

        static bool IsRegisteredTurret(Type turretType)
        {
            if (regEnabledField == null || regGetAmmoMethod == null) return false;
            if (!(bool)regEnabledField.GetValue(null)) return false;
            if (regGetAmmoDictField?.GetValue(null) is IDictionary ammoDict && ammoDict.Contains(turretType)) return true;
            if (regGetGunDictField?.GetValue(null) is IDictionary gunDict && gunDict.Contains(turretType)) return true;
            return false;
        }

        public bool Applies(Thing target)
        {
            var comp = GetCompAmmo(target, out _, out _);
            return comp != null && (bool)useAmmoProp.GetValue(comp) && (bool)hasMagazineProp.GetValue(comp);
        }

        public int CanAccept(Thing target, Thing item)
        {
            if (item == null) return 0;
            var comp = GetCompAmmo(target, out _, out bool isReloading);
            if (comp == null || isReloading) return 0;
            if (!(bool)useAmmoProp.GetValue(comp) || !(bool)hasMagazineProp.GetValue(comp)) return 0;

            var selected = selectedAmmoProp.GetValue(comp) as ThingDef;
            if (selected == null || item.def != selected) return 0;

            int missing = (int)missingProp.GetValue(comp);
            if (missing <= 0) return 0;

            int ammoPerItem = ammoCountField != null && ammoDefType != null && ammoDefType.IsInstanceOfType(selected)
                ? Math.Max(1, (int)ammoCountField.GetValue(selected))
                : 1;
            int itemsNeeded = missing / ammoPerItem;
            if (itemsNeeded <= 0) return 0;

            bool oneAtATime = reloadOneAtATimeField != null && propsProp?.GetValue(comp) is object p &&
                              (bool)reloadOneAtATimeField.GetValue(p);
            return oneAtATime ? 1 : itemsNeeded;
        }

        public void Accept(Thing target, Thing item)
        {
            if (item == null || item.Destroyed || item.stackCount <= 0) return;
            var comp = GetCompAmmo(target, out bool isAutoloader, out bool isReloading);
            if (comp == null || isReloading) return;
            if (!(bool)useAmmoProp.GetValue(comp) || !(bool)hasMagazineProp.GetValue(comp)) return;

            var selected = selectedAmmoProp.GetValue(comp) as ThingDef;
            if (selected == null || item.def != selected) return;

            var current = currentAmmoProp.GetValue(comp) as ThingDef;
            int curMag = (int)curMagCountProp.GetValue(comp);
            if (curMag > 0 && current != item.def)
            {
                if (isAutoloader && autoloaderDropAmmoMethod != null)
                    autoloaderDropAmmoMethod.Invoke(target, new object[] { false });
                else if (tryUnloadMethod != null)
                    tryUnloadMethod.Invoke(comp, new object[] { null, false });
            }

            loadAmmoMethod.Invoke(comp, new object[] { item, false });
            if (isAutoloader) target.Notify_ColorChanged();
        }
    }
}
