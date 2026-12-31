using System;
using System.Reflection;

namespace MoreSledders
{
    internal static class GameNames
    {
        private static readonly string[][] needs =
        {
            new[] { "Sled", "nothing in the Sled tab can reach your sled", "Controller.SnowmobileController", "SnowmobileController.controllerBase.mainBody", "SnowmobileController.controllerBase.meshInterpretter" },
            new[] { "Never bail", "you can still be thrown off", "RagDollManager.isRagdoll", "RagDollManager.SetRagdoll", "SnowmobileController.controllerBase.ragdollController", "SnowmobileController.ragDollCollisionController.TemporarilyDisable" },
            new[] { "Never bail", "you can still drown", "SnowmobileController.drowningTime" },
            new[] { "Teleport", "you cannot be moved", "SnowmobileController.controllerBase.respawnable.Respawn" },
            new[] { "Refuel", "the tank stays as it is", "SnowmobileController.SetFuel" },
            new[] { "Stuck in snow", "tricks and Fly can leave a stuck sled hanging", "SnowmobileController.isStuck" },
            new[] { "Gravity", "the gravity slider only reaches part of the sled", "AntiSwamp.gravityEffectedRigidbodies", "AntiSwamp.Simulate" },
            new[] { "Headlight", "the light keeps its normal strength", "SnowmobileController.controllerBase.headLightController", "HeadLight.Refresh" },
            new[] { "Fly", "Fly keeps the normal chase camera", "VirtualCameraManager.Follow", "VirtualCameraManager.Unfollow", "VirtualCamera.zoom", "VirtualCamera.fieldOfView" },
            new[] { "Places", "the list of places stays empty", "DiscoveryPointManager.get_discoveryPoints", "SpawnPointManager.get_AllSpawnPoints" },
            new[] { "Map", "teleporting from the map does not work", "MapViewController.mapDimensions", "MapPlayerMarkerManager.GetMarkers" },
            new[] { "Reveal map", "the map stays covered", "MapRevealManager.Reveal" },
            new[] { "Time", "the hour cannot be held", "TimeController.TimeOfDay", "TimeController.TweenTime", "EnvironmentOptionsUIController.GetClock" },
            new[] { "Weather", "the weather cannot be held", "WeatherManager.setupsInitial", "WeatherManager.Forecast", "WeatherManager.CreateFixedForecast", "WeatherSetup.displayName" },
            new[] { "Props", "only objects already on the map can be spawned", "GameDataContainer.gameData.levelProps.categories" },
            new[] { "Snow depth", "props and avalanches sink into the snow", "TerrainHelper.snowMaxDepth", "TerrainHelper.snowSplatmapThreshold", "TerrainHelper.snowSplatmapMin" },
            new[] { "Hide HUD", "the game's own HUD stays on screen", "HudVisibilityController.RequestHideHud", "HudVisibilityController.ReleaseHideRequest" },
            new[] { "Riders", "other riders do not show up", "SnowmobileControllerRemote.get_ControllerBase.mainBody", "SnowmobileControllerRemote.playerOverheadDisplay.get_Text", "SnowmobileControllerRemote.get_clientId" },
            new[] { "Paint", "sleds keep their own paint", "SnowmobileStructure" },
            new[] { "Shockwave", "explosions have no picture", "SnowmobileVFXController" },
            new[] { "Server", "the player list stays empty", "NetClient.players", "NetClient.LocalPlayer.NIBABNKPEKH", "NetClient.LocalClientId" },
            new[] { "Server", "the host settings cannot be changed", "NetServer.KLAPIHDHMMB.FAABEHGODBJ.LOHEJGJIMHG", "NetServer.MDENMJKLHBH", "EnvironmentOptionsManager.BMBAGBOPJON" },
            new[] { "Server", "kicking does not work", "BIMHPJPECDH", "MHGPLJPOELA", "NetClient.netInterface.MDNBFANMMHH", "NetClient.netInterface.FGFICFGOCDL" },
            new[] { "Server", "the chat list stays empty", "ChatController.JNKKPPOBANF", "ChatController.IsMuted", "ChatController.ToggleMute", "CIHNIGOGAIF" }
        };

        internal static void Check()
        {
            foreach (var row in needs)
                for (int i = 2; i < row.Length; i++)
                    if (!Exists(row[i]))
                    {
                        Compat.Missing(row[0], row[i], row[1]);
                        break;
                    }
        }

        internal static bool Exists(string path)
        {
            var parts = path.Split('.');
            var type = R.T(parts[0]);
            for (int i = 1; i < parts.Length && type != null; i++)
            {
                var next = Kind(type, parts[i]);
                if (next == null) return false;
                type = next;
            }
            return type != null;
        }

        private static Type Kind(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
                foreach (var member in t.GetMember(name, R.All | BindingFlags.DeclaredOnly))
                {
                    var field = member as FieldInfo;
                    if (field != null) return field.FieldType;
                    var property = member as PropertyInfo;
                    if (property != null) return property.PropertyType;
                    var method = member as MethodInfo;
                    if (method != null) return method.ReturnType;
                }
            foreach (var parent in type.GetInterfaces())
            {
                var method = parent.GetMethod(name);
                if (method != null) return method.ReturnType;
            }
            var getter = type.GetMethod("get_" + name, R.All, null, Type.EmptyTypes, null);
            return getter == null ? null : getter.ReturnType;
        }
    }
}
