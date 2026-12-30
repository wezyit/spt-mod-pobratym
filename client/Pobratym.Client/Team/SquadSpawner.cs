using Comfort.Common;
using EFT;
using Diz.Jobs;
using EFT.Bots;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;

namespace Pobratym.Client.Team;

/// <summary>
/// Brings the teammates into the raid next to the player, with the game's own bot creator.
/// It goes on one step per frame, on the main thread, waiting for the game's tasks to end.
/// </summary>
internal sealed class SquadSpawner
{
    private const string Route = "/client/pobratym/squad";
    private readonly Player _player;
    private bool IsScav => _player.Side == EPlayerSide.Savage;
    private readonly Action<BotOwner> _arrived;
    private readonly IEnumerator<NativeTask?> _steps;

    public BotsGroup? Group { get; private set; }
    public bool Done { get; private set; }

    public SquadSpawner(Player player, Action<BotOwner> arrived)
    {
        _player = player;
        _arrived = arrived;
        _steps = Run();
    }

    public void Tick()
    {
        if (Done || _steps.Current is { IsCompleted: false })
        {
            return;
        }

        try
        {
            if (_steps.Current is { IsFaulted: true } failed)
            {
                throw new InvalidOperationException(failed.Exception?.ToString() ?? "The game's task failed");
            }

            Done = !_steps.MoveNext();
        }
        catch
        {
            Done = true;
            // Runs the clean-up of the step that failed
            _steps.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        if (!Done)
        {
            Done = true;
            _steps.Dispose();
        }
    }

    private IEnumerator<NativeTask?> Run()
    {
        while (!IsReady())
        {
            yield return null;
        }

        var controller = Singleton<IBotGame>.Instance.BotsController;
        var spawner = controller.BotSpawner;
        var creator = spawner._botCreator.TryCast<BotCreatorClient>() ?? throw new InvalidOperationException("This raid creates bots in an unknown way");

        var asked = Ask(creator, IsScav);
        yield return asked;
        var profiles = new List<Profile>();
        foreach (var descriptor in asked.Result ?? throw new InvalidOperationException("No answer about the teammates"))
        {
            var profile = new Profile(descriptor);
            // The server has to call every bot "Savage"; for PMCs the game wants the real side
            profile.Info.Side = profile.Info.Settings.Role switch
            {
                WildSpawnType.pmcBEAR => EPlayerSide.Bear,
                WildSpawnType.pmcUSEC => EPlayerSide.Usec,
                _ => EPlayerSide.Savage,
            };
            profile.Info.GroupId = _player.Profile.Info.GroupId;
            profile.Info.TeamId = _player.Profile.Info.TeamId;
            Plugin.Logger.LogInfo($"{profile.Info.Nickname} shoots as a {profile.Info.Settings.BotDifficulty} bot");
            profiles.Add(profile);
        }

        Plugin.Logger.LogInfo($"{profiles.Count} teammates to bring in");
        for (var i = 0; i < profiles.Count; i++)
        {
            var profile = profiles[i];
            var prefabs = new Il2CppSystem.Collections.Generic.List<ResourceKey>(profile.GetAllPrefabPaths(false));
            yield return Singleton<ObjectsFactory>.Instance.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid,
                ObjectsFactory.AssemblyType.Local, prefabs.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(),
                JobYieldPriority.General, null, ObjectsFactory.DefaultCancellationToken);

            var place = PlaceNear(_player, i);
            var zone = spawner.GetClosestZone(place, out _);
            var corePoint = controller.CoversData.GetClosest(place).CorePointInGame.Id;
            var together = new BotSpawnParams { ShallBeGroup = new ShallBeGroupParams(true, false, profiles.Count + 1) };
            var data = BotCreationData.CreateWithoutProfile(new GetProfileDataParams(
                profile.Info.Side, profile.Info.Settings.Role, profile.Info.Settings.BotDifficulty, 0f, together).Cast<IGetProfileData>());
            data.AddProfile(profile);
            data.AddPosition(place, corePoint);

            // The spawner counts bots on their way, and takes one off when it activates them
            var handedOver = false;
            spawner._inSpawnProcess++;
            try
            {
                yield return creator.ActivateBot(profile, new PositionNote(place, corePoint, false), zone, new BotSpawnBossAndGroupParams(false, true),
                    new Func<BotOwner, BotZone, BotSpawnBossAndGroupParams, BotsGroup>((bot, where, _) => GroupFor(spawner, bot, where, profiles.Count)),
                    new Action<BotOwner>(bot =>
                    {
                        try
                        {
                            handedOver = true;
                            var watch = new Il2CppSystem.Diagnostics.Stopwatch();
                            watch.Start();
                            spawner.ActivateBotCallback(bot, data, new Action<BotOwner>(_ => { }), true, watch);
                            _arrived(bot);
                        }
                        catch (Exception e)
                        {
                            // An exception must not reach the game's own code
                            Plugin.Logger.LogError(e);
                        }
                    }),
                    spawner.GetCancelToken());
            }
            finally
            {
                if (!handedOver)
                {
                    spawner._inSpawnProcess--;
                }
            }
        }

        // Otherwise the game may put strangers in the same group
        Group?.Lock();
    }

    private bool IsReady() =>
        Singleton<IBotGame>.Instantiated && Singleton<IBotGame>.Instance is { Status: GameStatus.Started, BotsController: { BotSpawner: not null, CoversData: not null } }
        && Singleton<ObjectsFactory>.Instantiated;

    private static Il2CppSystem.Threading.Tasks.Task<Il2CppReferenceArray<ProfileDescriptor>> Ask(BotCreatorClient creator, bool scav)
    {
        // The game's own session: it packs the request and reads the profiles exactly as it does for every bot
        var session = creator._creatorProfile?.TryCast<BotProfileClient>()?._backEndSession?.TryCast<ClientBackendSession>()
            ?? (Singleton<ClientApplication<IEftSession>>.Instantiated
                ? Singleton<ClientApplication<IEftSession>>.Instance.GetClientBackEndSession()?.TryCast<ClientBackendSession>()
                : null)
            ?? throw new InvalidOperationException("The game's connection to the server was not found");
        return session.Send<Il2CppReferenceArray<ProfileDescriptor>>(new SendRequest
        {
            Url = session._backendUrls.Main + Route + (scav ? "/scav" : ""),
            Params = EmptyJson(),
            Retries = new Il2CppSystem.Nullable<byte>(SendRequest.DefaultRetries),
        });
    }

    /// <summary>The game's JSON library has the same name as the normal one, so its classes can't be used by name from here.</summary>
    private static unsafe Il2CppSystem.Object EmptyJson()
    {
        var type = IL2CPP.GetIl2CppClass("Newtonsoft.Json.dll", "Newtonsoft.Json.Linq", "JObject");
        if (type == IntPtr.Zero)
        {
            throw new InvalidOperationException("The game's JSON library was not found");
        }

        IL2CPP.il2cpp_runtime_class_init(type);
        var parse = IL2CPP.GetIl2CppMethod(type, false, "Parse", "Newtonsoft.Json.Linq.JObject", "System.String");
        if (parse == IntPtr.Zero)
        {
            throw new InvalidOperationException("The game's JSON library has no JObject.Parse");
        }

        var argument = IL2CPP.ManagedStringToIl2Cpp("{}");
        var error = IntPtr.Zero;
        var result = IL2CPP.il2cpp_runtime_invoke(parse, IntPtr.Zero, (void**)&argument, ref error);
        Il2CppException.RaiseExceptionIfNecessary(error);
        return new Il2CppSystem.Object(result);
    }

    private BotsGroup GroupFor(BotSpawner spawner, BotOwner bot, BotZone zone, int count)
    {
        if (Group == null)
        {
            Group = spawner.CreateNewGroup(bot, zone);
            Group.TargetMembersCount = count;
            MateSquad.Befriend(Group, _player);
            Loyalty.Guard(Group);
        }

        return Group;
    }

    /// <summary>A free spot two or three metres from the player, on ground where bots can walk.</summary>
    private static Vector3 PlaceNear(Player player, int number)
    {
        var center = player.Position;
        for (var i = 0; i < 8; i++)
        {
            // Behind the player first, then all around
            var angle = 180f + (i % 2 == 0 ? 1 : -1) * 40f * ((i + 1) / 2) + number * 70f;
            var wanted = center + Quaternion.Euler(0f, player.Transform.rotation.eulerAngles.y + angle, 0f) * Vector3.forward * 2.5f;
            // Without a wall in between, or they could start on the other side of it
            if (NavMesh.SamplePosition(wanted, out var hit, 1f, NavMesh.AllAreas) && !NavMesh.Raycast(center, hit.position, out _, NavMesh.AllAreas))
            {
                return hit.position;
            }
        }

        return NavMesh.SamplePosition(center, out var near, 3f, NavMesh.AllAreas) ? near.position : center;
    }
}
