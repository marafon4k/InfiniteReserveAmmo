using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Timers;
using Microsoft.Extensions.Logging;

namespace InfiniteReserveAmmo;

[MinimumApiVersion(80)]
public sealed class InfiniteReserveAmmoPlugin : BasePlugin
{
    public override string ModuleName => "InfiniteReserveAmmo";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "MARAFON";
    public override string ModuleDescription => "Keeps reserve ammo effectively infinite for all players.";

    private const ushort ReserveValue = 999;
    private const string InfiniteAmmoCvar = "sv_infinite_ammo";
    private float _nextEnforceAt;

    private static readonly HashSet<string> ExcludedWeapons =
    [
        // grenades
        "weapon_hegrenade",
        "weapon_flashbang",
        "weapon_smokegrenade",
        "weapon_molotov",
        "weapon_incgrenade",
        "weapon_decoy",

        // special
        "weapon_taser",
        "weapon_healthshot",
        "weapon_c4",

        // melee
        "weapon_knife",
        "weapon_knife_t",
        "weapon_bayonet",
        "weapon_fists"
    ];

    public override void Load(bool hotReload)
    {
        Logger.LogInformation("{Plugin} loaded (hotReload={HotReload})", ModuleName, hotReload);

        // Ensure we do NOT globally enable infinite grenades/Zeus.
        DisableGlobalInfiniteAmmo();
        RegisterListener<Listeners.OnMapStart>(_ => DisableGlobalInfiniteAmmo());

        AddCommand(
            "css_infammo_debug",
            "Prints current weapon ammo/reserve debug info",
            DebugCommand
        );

        // Enforce often; do it on tick after game logic.
        RegisterListener<Listeners.OnServerPostEntityThink>(OnPostEntityThink);

        AddTimer(
            0.25f,
            RefillAllPlayersReserveAmmo,
            TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE
        );
    }

    private void OnPostEntityThink()
    {
        // Throttle to ~10x per second (cheaper than every tick).
        var now = Server.CurrentTime;
        if (now < _nextEnforceAt)
            return;

        _nextEnforceAt = now + 0.10f;
        RefillAllPlayersReserveAmmo();
    }

    [GameEventHandler]
    public HookResult OnWeaponFire(EventWeaponFire @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player == null || !player.IsValid)
            return HookResult.Continue;

        // After shot the reserve might update; resync shortly after.
        AddTimer(0.01f, () => RefillPlayerReserveAmmo(player), TimerFlags.STOP_ON_MAPCHANGE);
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnWeaponReload(EventWeaponReload @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player == null || !player.IsValid)
            return HookResult.Continue;

        // Reloading is asynchronous; wait a tick so the game applies its ammo changes,
        // then restore reserve for firearms only.
        AddTimer(0.05f, () => RefillPlayerReserveAmmo(player), TimerFlags.STOP_ON_MAPCHANGE);
        return HookResult.Continue;
    }

    private void DisableGlobalInfiniteAmmo()
    {
        try
        {
            var cvar = ConVar.Find(InfiniteAmmoCvar);
            if (cvar != null)
            {
                cvar.StringValue = "0";
                return;
            }
        }
        catch
        {
            // ignore and fallback
        }

        Server.ExecuteCommand($"{InfiniteAmmoCvar} 0");
    }

    private void RefillAllPlayersReserveAmmo()
    {
        foreach (var player in Utilities.GetPlayers())
        {
            RefillPlayerReserveAmmo(player);
        }
    }

    private void RefillPlayerReserveAmmo(CCSPlayerController? player)
    {
        if (player == null || !player.IsValid)
            return;

        var pawn = player.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
            return;

        var weaponServices = pawn.WeaponServices;
        if (weaponServices == null)
            return;

        var weapon = weaponServices.ActiveWeapon.Value;
        if (weapon == null || !weapon.IsValid)
            return;

        var weaponName = weapon.GetWeaponName();
        if (weaponName != null)
        {
            if (ExcludedWeapons.Contains(weaponName))
                return;

            // Exclude any knife variants.
            if (weaponName.StartsWith("weapon_knife", StringComparison.Ordinal))
                return;
        }

        var vdata = weapon.VData;
        if (vdata == null)
            return;

        if (vdata.MaxClip1 <= 1)
            return;

        var ammoType = (int)vdata.PrimaryAmmoType;
        if (ammoType < 0)
            return;

        if (ammoType < weaponServices.Ammo.Length)
            weaponServices.Ammo[ammoType] = ReserveValue;

        var reserveSpan = weapon.ReserveAmmo;
        // Different builds may map ammoType differently; set both [ammoType] and [0] if available.
        if (reserveSpan.Length > 0)
            reserveSpan[0] = ReserveValue;
        if (ammoType < reserveSpan.Length)
            reserveSpan[ammoType] = ReserveValue;

        Utilities.SetStateChanged(weapon, "CBasePlayerWeapon", "m_pReserveAmmo");
    }

    private void DebugCommand(CCSPlayerController? caller, CommandInfo info)
    {
        var target = caller;
        if (target == null || !target.IsValid)
            return;

        var pawn = target.PlayerPawn?.Value;
        var ws = pawn?.WeaponServices;
        var weapon = ws?.ActiveWeapon.Value;

        if (pawn == null || ws == null || weapon == null || !weapon.IsValid)
        {
            Logger.LogInformation("infammo_debug: missing pawn/ws/weapon");
            return;
        }

        var weaponName = weapon.GetWeaponName() ?? "<null>";
        var vdata = weapon.VData;
        var ammoType = vdata == null ? -1 : (int)vdata.PrimaryAmmoType;

        var wsAmmo = (ammoType >= 0 && ammoType < ws.Ammo.Length) ? ws.Ammo[ammoType] : (ushort)0;
        var reserve = weapon.ReserveAmmo;
        var reserve0 = reserve.Length > 0 ? reserve[0] : -1;
        var reserveAt = (ammoType >= 0 && ammoType < reserve.Length) ? reserve[ammoType] : -1;

        Logger.LogInformation(
            "infammo_debug: weapon={Weapon} maxClip1={MaxClip1} reserveAsClips={ReserveAsClips} ammoType={AmmoType} wsAmmo={WsAmmo} reserveLen={ReserveLen} reserve[0]={Reserve0} reserve[ammoType]={ReserveAt} clip1={Clip1}",
            weaponName,
            vdata?.MaxClip1 ?? -1,
            vdata?.ReserveAmmoAsClips ?? false,
            ammoType,
            wsAmmo,
            reserve.Length,
            reserve0,
            reserveAt,
            weapon.Clip1
        );
    }
}

