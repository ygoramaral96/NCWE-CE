// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NCWE.Formats.Animation;

public static class Open77Examples
{
	public sealed record Clip(string Id, string Name, double Duration);

	private const string MainScript = "-- Gives every player the package once ready, and plays its clips on chat commands.\r\n-- ANIM_STYLE, ANIM_CLIPS, ANIM_CLIP_PACKAGE come from clips.lua (rewritten by NCWE Studio).\r\nlocal playing = {}\r\n\r\nlocal function reply(source, raw, ok, text)\r\n    print('[anim] ' .. text)\r\n    if source ~= nil and source > 0 then\r\n        TriggerClientEvent('open77:command:result', source, raw or '', ok == true, text)\r\n    end\r\nend\r\n\r\nlocal function give(playerId)\r\n    local ok, result = Open77.locomotion.set(playerId, ANIM_STYLE, { resetOnDeath = false })\r\n    print(('[anim] %s for player %s: %s %s'):format(ANIM_STYLE, tostring(playerId), tostring(ok), tostring(result)))\r\n    return ok, result\r\nend\r\n\r\n-- The player must be ready and alive: a short wait after onPlayerReady.\r\nAddEventHandler('onPlayerReady', function(playerId)\r\n    playerId = tonumber(playerId)\r\n    CreateThread(function()\r\n        Wait(3000)\r\n        give(playerId)\r\n    end)\r\nend)\r\n\r\nlocal function find(id)\r\n    for _, clip in ipairs(ANIM_CLIPS) do\r\n        if clip.id == id or clip.name:lower() == tostring(id):lower() then return clip end\r\n    end\r\nend\r\n\r\nRegisterCommand('anim', function(source, args, raw)\r\n    source = tonumber(source)\r\n    local what = args[1]\r\n    if what == nil then return reply(source, raw, false, 'usage: /anim <clip> [speed] | /anim stop | /anims') end\r\n    if what == 'stop' then\r\n        local ok, result = Open77.locomotion.stopClip(source, playing[source], 160)\r\n        playing[source] = nil\r\n        return reply(source, raw, ok, 'stopped: ' .. tostring(result))\r\n    end\r\n    local clip = find(what)\r\n    if clip == nil then return reply(source, raw, false, 'no clip ' .. tostring(what) .. ' (/anims lists them)') end\r\n    local ok, handle = Open77.locomotion.playClip(source, clip.id, { speed = tonumber(args[2]) or 1.0, blendInMs = 120, blendOutMs = 160 })\r\n    if not ok then\r\n        -- Not given yet (or taken back): give it, then try again.\r\n        give(source)\r\n        ok, handle = Open77.locomotion.playClip(source, clip.id, { speed = tonumber(args[2]) or 1.0, blendInMs = 120, blendOutMs = 160 })\r\n    end\r\n    if ok then playing[source] = handle end\r\n    reply(source, raw, ok, ok and ('playing ' .. clip.name) or ('refused: ' .. tostring(handle)))\r\nend, false)\r\n\r\n-- Third person and back: a player sees their own animations.\r\nRegisterCommand('view', function(source, args, raw)\r\n    TriggerClientEvent('anim:view', tonumber(source))\r\nend, false)\r\n\r\nRegisterCommand('anims', function(source, args, raw)\r\n    local names = {}\r\n    for _, clip in ipairs(ANIM_CLIPS) do names[#names + 1] = clip.id end\r\n    reply(tonumber(source), raw, true, 'clips: ' .. table.concat(names, ', '))\r\nend, false)\r\n";

	private const string ClientScript = "-- /view: third person (to see your own animations), then first person again.\r\nlocal third = false\r\n\r\nRegisterNetEvent('anim:view', function()\r\n    third = not third\r\n    if third then\r\n        local ok, reason = Open77.camera.configureThirdPerson({ style = 'shoulder', transition = 0.35,\r\n            hip = { distance = 3.2, offset = { x = 0, y = 0, z = 0.1 }, fov = 70 },\r\n            explore = { distance = 3.2, offset = { x = 0, y = 0, z = 0.1 }, fov = 70 } })\r\n        local set, why = Open77.perspective.setThirdPerson(true, true)\r\n        if not ok or not set then print('[anim] third person refused: ' .. tostring(reason or why)) end\r\n    else\r\n        Open77.camera.resetThirdPerson()\r\n        Open77.perspective.clearThirdPersonOverride()\r\n    end\r\nend)\r\n";

	public static string ExampleResourceName(string styleId)
	{
		return styleId.ToLowerInvariant().Replace('-', '_') + "_example";
	}

	public static string Manifest(string resourceName, string packageResource)
	{
		return $"-- open77.lua of your gameplay resource\r\nresource '{resourceName}'\r\nserver_script 'server/main.lua'\r\ndependency '{packageResource}'\r\npermissions {{ 'locomotion.control', 'locomotion.read' }}";
	}

	public static string ServerSnippet(string styleId, IReadOnlyList<Clip> clips, bool clipPackage)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("-- server/main.lua");
		stringBuilder.AppendLine(clipPackage ? "-- A clip package: the game keeps moving the player; its clips play when the script asks." : "-- A locomotion style: once set, Open77 plays its states as the player moves.");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(61, 1, stringBuilder2);
		handler.AppendLiteral("Open77.locomotion.set(playerId, '");
		handler.AppendFormatted(styleId);
		handler.AppendLiteral("', { resetOnDeath = false })");
		stringBuilder3.AppendLine(ref handler);
		foreach (Clip item in clips.Take(6))
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(120, 3, stringBuilder2);
			handler.AppendLiteral("local ok, handle = Open77.locomotion.playClip(playerId, '");
			handler.AppendFormatted(item.Id);
			handler.AppendLiteral("', { speed = 1.0, blendInMs = 120, blendOutMs = 160 })  -- ");
			handler.AppendFormatted(item.Name);
			handler.AppendLiteral(", ");
			handler.AppendFormatted(item.Duration.ToString("0.##", CultureInfo.InvariantCulture));
			handler.AppendLiteral(" s");
			stringBuilder4.AppendLine(ref handler);
		}
		if (clips.Count > 0)
		{
			stringBuilder.AppendLine("Open77.locomotion.stopClip(playerId, handle, 160)");
		}
		stringBuilder.AppendLine("Open77.locomotion.reset(playerId)  -- back to the game's own animations");
		return stringBuilder.ToString();
	}

	public static string WriteExampleResource(string parent, string packageResource, string styleId, string styleName, IReadOnlyList<Clip> clips, bool clipPackage)
	{
		string text = ExampleResourceName(styleId);
		string text2 = Path.Combine(parent, text);
		Directory.CreateDirectory(Path.Combine(text2, "server"));
		string path = Path.Combine(text2, "open77.lua");
		if (!File.Exists(path))
		{
			File.WriteAllText(path, $"-- Example gameplay resource for {Lua(styleName)}, written by NCWE Studio's animation studio.\r\n-- It gives every player the package once ready and plays its clips on chat commands:\r\n--   /anim <clip> [speed]   /anim stop   /anims   /view (third person, to see yourself)\r\n-- Change it as you like: NCWE only rewrites server/clips.lua (the package's clips) at each export.\r\nresource '{text}'\r\nversion '1.0.0'\r\nserver_script 'server/clips.lua'\r\nserver_script 'server/main.lua'\r\nclient_script 'client/main.lua'\r\ndependency '{packageResource}'\r\npermissions {{ 'locomotion.control', 'locomotion.read', 'network.events', 'perspective.policy', 'camera.style' }}\r\n");
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("-- Written by NCWE Studio at each export of the package: do not edit (main.lua is yours).");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 1, stringBuilder2);
		handler.AppendLiteral("ANIM_STYLE = '");
		handler.AppendFormatted(styleId);
		handler.AppendLiteral("'");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder2);
		handler.AppendLiteral("ANIM_CLIP_PACKAGE = ");
		handler.AppendFormatted(clipPackage ? "true" : "false");
		stringBuilder4.AppendLine(ref handler);
		stringBuilder.AppendLine("ANIM_CLIPS = {");
		foreach (Clip clip in clips)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(40, 3, stringBuilder2);
			handler.AppendLiteral("    { id = '");
			handler.AppendFormatted(clip.Id);
			handler.AppendLiteral("', name = '");
			handler.AppendFormatted(Lua(clip.Name));
			handler.AppendLiteral("', duration = ");
			handler.AppendFormatted(clip.Duration.ToString("0.###", CultureInfo.InvariantCulture));
			handler.AppendLiteral(" },");
			stringBuilder5.AppendLine(ref handler);
		}
		stringBuilder.AppendLine("}");
		File.WriteAllText(Path.Combine(text2, "server", "clips.lua"), stringBuilder.ToString());
		string path2 = Path.Combine(text2, "server", "main.lua");
		if (!File.Exists(path2))
		{
			File.WriteAllText(path2, "-- Gives every player the package once ready, and plays its clips on chat commands.\r\n-- ANIM_STYLE, ANIM_CLIPS, ANIM_CLIP_PACKAGE come from clips.lua (rewritten by NCWE Studio).\r\nlocal playing = {}\r\n\r\nlocal function reply(source, raw, ok, text)\r\n    print('[anim] ' .. text)\r\n    if source ~= nil and source > 0 then\r\n        TriggerClientEvent('open77:command:result', source, raw or '', ok == true, text)\r\n    end\r\nend\r\n\r\nlocal function give(playerId)\r\n    local ok, result = Open77.locomotion.set(playerId, ANIM_STYLE, { resetOnDeath = false })\r\n    print(('[anim] %s for player %s: %s %s'):format(ANIM_STYLE, tostring(playerId), tostring(ok), tostring(result)))\r\n    return ok, result\r\nend\r\n\r\n-- The player must be ready and alive: a short wait after onPlayerReady.\r\nAddEventHandler('onPlayerReady', function(playerId)\r\n    playerId = tonumber(playerId)\r\n    CreateThread(function()\r\n        Wait(3000)\r\n        give(playerId)\r\n    end)\r\nend)\r\n\r\nlocal function find(id)\r\n    for _, clip in ipairs(ANIM_CLIPS) do\r\n        if clip.id == id or clip.name:lower() == tostring(id):lower() then return clip end\r\n    end\r\nend\r\n\r\nRegisterCommand('anim', function(source, args, raw)\r\n    source = tonumber(source)\r\n    local what = args[1]\r\n    if what == nil then return reply(source, raw, false, 'usage: /anim <clip> [speed] | /anim stop | /anims') end\r\n    if what == 'stop' then\r\n        local ok, result = Open77.locomotion.stopClip(source, playing[source], 160)\r\n        playing[source] = nil\r\n        return reply(source, raw, ok, 'stopped: ' .. tostring(result))\r\n    end\r\n    local clip = find(what)\r\n    if clip == nil then return reply(source, raw, false, 'no clip ' .. tostring(what) .. ' (/anims lists them)') end\r\n    local ok, handle = Open77.locomotion.playClip(source, clip.id, { speed = tonumber(args[2]) or 1.0, blendInMs = 120, blendOutMs = 160 })\r\n    if not ok then\r\n        -- Not given yet (or taken back): give it, then try again.\r\n        give(source)\r\n        ok, handle = Open77.locomotion.playClip(source, clip.id, { speed = tonumber(args[2]) or 1.0, blendInMs = 120, blendOutMs = 160 })\r\n    end\r\n    if ok then playing[source] = handle end\r\n    reply(source, raw, ok, ok and ('playing ' .. clip.name) or ('refused: ' .. tostring(handle)))\r\nend, false)\r\n\r\n-- Third person and back: a player sees their own animations.\r\nRegisterCommand('view', function(source, args, raw)\r\n    TriggerClientEvent('anim:view', tonumber(source))\r\nend, false)\r\n\r\nRegisterCommand('anims', function(source, args, raw)\r\n    local names = {}\r\n    for _, clip in ipairs(ANIM_CLIPS) do names[#names + 1] = clip.id end\r\n    reply(tonumber(source), raw, true, 'clips: ' .. table.concat(names, ', '))\r\nend, false)\r\n");
		}
		string path3 = Path.Combine(text2, "client", "main.lua");
		if (!File.Exists(path3))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path3));
			File.WriteAllText(path3, "-- /view: third person (to see your own animations), then first person again.\r\nlocal third = false\r\n\r\nRegisterNetEvent('anim:view', function()\r\n    third = not third\r\n    if third then\r\n        local ok, reason = Open77.camera.configureThirdPerson({ style = 'shoulder', transition = 0.35,\r\n            hip = { distance = 3.2, offset = { x = 0, y = 0, z = 0.1 }, fov = 70 },\r\n            explore = { distance = 3.2, offset = { x = 0, y = 0, z = 0.1 }, fov = 70 } })\r\n        local set, why = Open77.perspective.setThirdPerson(true, true)\r\n        if not ok or not set then print('[anim] third person refused: ' .. tostring(reason or why)) end\r\n    else\r\n        Open77.camera.resetThirdPerson()\r\n        Open77.perspective.clearThirdPersonOverride()\r\n    end\r\nend)\r\n");
		}
		File.WriteAllText(Path.Combine(text2, "README.txt"), Readme(text, packageResource, styleId, clips, clipPackage));
		return text2;
	}

	private static string Lua(string text)
	{
		return text.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", " ")
			.Replace("\n", " ");
	}

	private static string Readme(string name, string packageResource, string styleId, IReadOnlyList<Clip> clips, bool clipPackage)
	{
		return $"{name}: an example gameplay resource for the Open77 package {packageResource} (style id {styleId}).\r\n\r\nInstall on an Open77 server\r\n  1. Copy both folders, {packageResource} and {name}, into the server's resources folder.\r\n  2. In the server's config (server.jsonc): add both names to resources.load, and allow the\r\n     package's archive to be sent to players:  \"requiredMods\": {{ \"enabled\": true }}\r\n  3. Restart the server (or ensure both resources). Players restart their game once: new\r\n     game files are only read when the game starts.\r\n\r\nIn game\r\n  /anims                 lists the clips\r\n  /anim <clip> [speed]   plays one (speed 0.25 to 4)\r\n  /anim stop             stops it\r\n  /view                  third person (see yourself), again for first person\r\n{(clipPackage ? "The game keeps moving the player; clips play over it." : "The style plays as the player moves (idle, walk, run...); its clips can also be played with /anim.")}\r\n\r\nClips: {string.Join(", ", clips.Select((Clip c) => c.Id))}\r\n\r\nLua API: https://open2077.net/docs/custom-locomotion\r\n";
	}
}
