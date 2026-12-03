using System.Collections.Generic;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Every word the interface shows, by key. Screens never contain literal text: add a language by filling a second
    /// table and calling <see cref="Use"/>.
    /// </summary>
    public static class UiStrings
    {
        private static readonly Dictionary<string, string> English = new Dictionary<string, string>
        {
            // exterior
            ["ext.driver_door"] = "DRIVER'S DOOR", ["ext.passenger_door"] = "PASSENGER DOOR", ["ext.hood"] = "BONNET", ["ext.tailgate"] = "TAILGATE",
            ["ext.rear_door_l"] = "REAR DOOR, LEFT", ["ext.rear_door_r"] = "REAR DOOR, RIGHT", ["ext.roof_hatch"] = "ROOF HATCH", ["ext.glovebox"] = "GLOVEBOX", ["ext.engine_cover"] = "ENGINE COVER",
            ["act.drive"] = "DRIVE", ["act.ride"] = "RIDE", ["act.open"] = "OPEN", ["act.close"] = "CLOSE", ["act.get_out"] = "GET OUT",
            ["state.occupied"] = "OCCUPIED", ["state.open"] = "OPEN", ["state.closed"] = "CLOSED", ["state.moving"] = "STOP FIRST",
            // interior
            ["int.ignition"] = "IGNITION", ["int.lights"] = "LIGHTS", ["int.hazard"] = "HAZARD LIGHTS", ["int.turn"] = "INDICATORS", ["int.wipers"] = "WIPERS",
            ["int.gear"] = "GEARBOX", ["int.park"] = "PARKING BRAKE", ["int.transfer"] = "TRANSFER CASE", ["int.mode"] = "GEARBOX MODE", ["int.dome"] = "CAB LIGHT",
            ["int.ctis"] = "TYRE PRESSURE", ["int.door"] = "DOOR",
            ["act.key"] = "KEY", ["act.start"] = "HOLD: START", ["act.next"] = "NEXT", ["act.high_beam"] = "MAIN BEAM", ["act.toggle"] = "SWITCH", ["act.left"] = "LEFT", ["act.right"] = "RIGHT",
            ["act.up"] = "UP", ["act.down"] = "DOWN", ["act.range"] = "RANGE", ["act.diff"] = "DIFF LOCK", ["act.more_air"] = "MORE AIR", ["act.less_air"] = "LESS AIR", ["act.apply"] = "APPLY", ["act.release"] = "RELEASE",
            ["state.on"] = "ON", ["state.off"] = "OFF", ["state.running"] = "RUNNING", ["state.lights_off"] = "OFF", ["state.lights_park"] = "SIDE LIGHTS", ["state.lights_low"] = "DIPPED",
            ["state.applied"] = "APPLIED", ["state.released"] = "RELEASED", ["state.high"] = "HIGH RANGE", ["state.low"] = "LOW RANGE", ["state.locked"] = "LOCKED",
            ["state.left"] = "LEFT", ["state.right"] = "RIGHT", ["mode.auto"] = "AUTOMATIC", ["mode.assisted"] = "ASSISTED", ["mode.manual"] = "MANUAL",
            // cluster
            ["hud.kmh"] = "KM/H", ["hud.rpm"] = "RPM", ["chip.park"] = "P-BRAKE", ["chip.low"] = "LOW", ["chip.diff"] = "DIFF", ["chip.lights"] = "LIGHTS", ["chip.beam"] = "BEAM",
            ["chip.hazard"] = "HAZARD", ["chip.wipers"] = "WIPERS", ["chip.ign"] = "IGN", ["chip.air"] = "AIR",
            ["ctis.title"] = "TYRES", ["ctis.road"] = "ROAD", ["ctis.dirt"] = "DIRT", ["ctis.mud"] = "MUD", ["ctis.sand"] = "SAND / SNOW", ["ctis.bar"] = "BAR", ["ctis.flat"] = "FLAT",
            // hints
            ["hint.foot"] = "F  GET IN      ALT  POINT      E  READ",
            ["hint.seat"] = "F  GET OUT      ALT  POINT      TAB  LOOK FROM OUTSIDE",
            ["hint.seat.play"] = "F  GET OUT      ALT  POINT      ESC  MENU",
            // two players
            ["net.title"] = "TWO PLAYERS", ["net.single"] = "SINGLE PLAYER", ["net.host_steam"] = "HOST WITH STEAM", ["net.steam_join"] = "TO JOIN OVER STEAM, ACCEPT YOUR FRIEND'S INVITE",
            ["net.no_steam"] = "STEAM IS NOT BUILT IN", ["net.host_direct"] = "HOST DIRECTLY (LAN)", ["net.join_direct"] = "JOIN", ["net.invite"] = "INVITE A FRIEND", ["net.leave"] = "LEAVE",
            ["net.host"] = "YOU ARE THE HOST", ["net.guest"] = "YOU ARE THE GUEST", ["net.with"] = "WITH", ["net.driver"] = "DRIVER", ["net.passenger"] = "PASSENGER",
            ["net.empty"] = "EMPTY", ["net.you"] = "YOU", ["net.other"] = "OTHER PLAYER", ["net.close"] = "F1  CLOSE",
        };

        private static Dictionary<string, string> _table = English;

        public static void Use(Dictionary<string, string> table) => _table = table ?? English;

        public static string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            if (_table.TryGetValue(key, out string s) || English.TryGetValue(key, out s)) return s;
            return key;
        }
    }
}
