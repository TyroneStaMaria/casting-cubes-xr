using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using toio.Navigation;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace toio.Playground
{
    public sealed class ToioManager : MonoBehaviour
    {
        public const int MinSpeed = 30;
        public const int MaxSpeed = 115;
        public const int SpeedStep = 10;
        const string DriveSpeedKey = "toio.playground.driveSpeed";
        // Case-sensitive Bluetooth IDs in rover order, starting with Rover 1.
        static readonly string[] CubeIds = { "i3J", "46r", "t8j", "e0L" };
        public static int DefaultCubeCount => CubeIds.Length;
        int driveSpeed = MaxSpeed;

        /// <summary>Shared navigation speed in toio motor units, capped per cube on each tick.</summary>
        public int DriveSpeed
        {
            get => driveSpeed;
            set
            {
                int speed = Mathf.Clamp(value, MinSpeed, MaxSpeed);
                if (driveSpeed == speed) return;
                driveSpeed = speed;
                PlayerPrefs.SetInt(DriveSpeedKey, speed);
                PlayerPrefs.Save();
            }
        }

        public ToioBoard board;
        public ToioActor[] actors = Array.Empty<ToioActor>();
        public ConnectType connectType = ConnectType.Auto;
        public bool connectOnStart = true;
        public GameObject simulationRoot;

        public CubeManager Manager { get; private set; }
        public bool IsConnecting { get; private set; }
        public string Status { get; private set; } = "Disconnected";

        readonly List<ToioObstacle> obstacles = new List<ToioObstacle>();
        bool scanning, reconnect;
        float nextScan;
        RectInt lastRect;
        int lastMargin;
        Matrix4x4 lastBoardMatrix;

        ConnectType Mode => connectType == ConnectType.Auto ? CubeScanner.actualTypeOfAuto : connectType;

        void Awake()
        {
            driveSpeed = Mathf.Clamp(PlayerPrefs.GetInt(DriveSpeedKey, driveSpeed), MinSpeed, MaxSpeed);
            SetSimulationActive();
            foreach (var actor in actors)
                if (actor) actor.manager = this;
        }

        void Start()
        {
            if (connectOnStart) Connect();
        }

        void OnDisable() => Disconnect();

        void SetSimulationActive()
        {
            if (simulationRoot) simulationRoot.SetActive(Mode == ConnectType.Simulator);
        }

        public void SwitchMode(ConnectType mode)
        {
            Disconnect();
            connectType = mode;
            Connect();
        }

        public void Connect()
        {
            if (!isActiveAndEnabled) return;
            if (scanning)
            {
                if (Manager == null) reconnect = true;
                return;
            }

            Disconnect();
            if (!board || !Array.Exists(actors, actor => actor != null))
            {
                Status = "Assign a board and at least one actor";
                return;
            }
            SetSimulationActive();
            Manager = Mode == ConnectType.Real ? new PhysicalCubes() : new CubeManager(Mode);
            ConnectAsync(Manager).Forget();
        }

        async UniTask ConnectAsync(CubeManager session, bool retry = false)
        {
            scanning = true;
            // Background discovery must not suspend controls for already connected cubes.
            IsConnecting = !retry;
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!retry && session is PhysicalCubes)
                {
                    Status = "Waiting for Bluetooth permission";
                    bool granted = await RequestPermissions();
                    if (Manager != session) return;
                    if (!granted)
                    {
                        Status = "Bluetooth permission required";
                        Manager = null;
                        return;
                    }
                }
#endif
                if (!retry) Status = "Scanning for cubes";
                if (session is PhysicalCubes physical) await physical.ConnectMissing(this);
                else await ConnectSimulators(session);
                UpdateStatus();
            }
            catch (Exception error)
            {
                if (Manager != session) return;
                if (!retry) Disconnect();
                Status = "Connection failed. " + error.Message;
                Debug.LogException(error, this);
            }
            finally
            {
                // The SDK scan cannot be cancelled. Drain it before starting a replacement.
                if (Manager != session)
                {
                    session.DisconnectAll();
                    CubeNavigator.ClearGNavigators();
                }
                nextScan = Time.unscaledTime + 5;
                scanning = IsConnecting = false;
                if (reconnect && this && isActiveAndEnabled) Connect();
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static async UniTask<bool> RequestPermissions()
        {
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            int api = version.GetStatic<int>("SDK_INT");
            var required = api >= 31
                ? new[] { "android.permission.BLUETOOTH_SCAN", "android.permission.BLUETOOTH_CONNECT" }
                : new[] { api >= 29 ? Permission.FineLocation : Permission.CoarseLocation };
            var missing = Array.FindAll(required, name => !Permission.HasUserAuthorizedPermission(name));
            if (missing.Length == 0) return true;

            var result = new UniTaskCompletionSource<bool>();
            var callbacks = new PermissionCallbacks();
            int remaining = missing.Length;
            callbacks.PermissionGranted += _ =>
            {
                if (--remaining == 0) result.TrySetResult(true);
            };
            callbacks.PermissionDenied += _ => result.TrySetResult(false);
            callbacks.PermissionRequestDismissed += _ => result.TrySetResult(false);
            Permission.RequestUserPermissions(missing, callbacks);
            return await result.Task;
        }
#endif

        async UniTask ConnectSimulators(CubeManager session)
        {
            await session.MultiConnect(Array.FindAll(actors, actor => actor != null).Length);
            if (Manager != session) return;
            RefreshObstacles();
            // The SDK sorts simulated cubes by position. Keep Sim Cube 1 with Rover 1.
            var simulators = session.connectedNavigators;
            simulators.Sort((a, b) => string.CompareOrdinal(a.cube.localName, b.cube.localName));
            foreach (var navigator in simulators)
            {
                var actor = Array.Find(actors, a => a && a.Cube == null);
                if (actor) actor.Bind(navigator);
                if (Manager != session) return;
            }
        }

        static BLEPeripheralInterface FindDevice(IEnumerable<BLEPeripheralInterface> devices, string id)
        {
            // The SDK's Cube.id is a Bluetooth address. Match the advertised name,
            // including the complete names used by older and newer firmware.
            BLEPeripheralInterface match = null;
            foreach (var device in devices)
            {
                string name = device.device_name;
                if (name != id && name != $"toio-{id}" && name != $"toio-{id} (toio Core Cube)" &&
                    name != $"toio Core Cube-{id}") continue;
                if (match != null) return null; // Two devices with the same ID are ambiguous.
                match = device;
            }
            return match;
        }

        sealed class PhysicalCubes : CubeManager
        {
            public PhysicalCubes() : base(ConnectType.Real) { }

            public async UniTask ConnectMissing(ToioManager manager)
            {
                // MultiConnect limits the scan by signal strength before we can filter by ID.
                var devices = new Dictionary<string, BLEPeripheralInterface>();
                await scanner.StartScan(found =>
                {
                    foreach (var device in found)
                        if (!device.isConnected) devices[device.device_address] = device;
                }, waitSeconds: 2);

                for (int i = 0; i < manager.actors.Length && i < CubeIds.Length; i++)
                {
                    if (manager.Manager != this) return;
                    var actor = manager.actors[i];
                    if (!actor || actor.Cube != null) continue;
                    var device = FindDevice(devices.Values, CubeIds[i]);
                    if (device == null) continue;

                    bool freshPose = true;
                    if (cubeTable.TryGetValue(device.device_address, out var cube))
                    {
                        // The SDK keeps the previous grounded flag and pose across reconnects.
                        freshPose = false;
                        cube.idCallback.AddListener(nameof(PhysicalCubes), _ => freshPose = true);
                        try { await ReConnect(cube); }
                        finally { cube.idCallback.RemoveListener(nameof(PhysicalCubes)); }
                    }
                    else
                    {
                        cube = await connecter.Connect(device);
                        AddCube(cube);
                    }
                    if (manager.Manager != this) return;
                    if (cube == null || !cube.isConnected) continue;
                    manager.RefreshObstacles();
                    actor.Bind(navigators.Find(nav => nav.cube == cube), freshPose);
                    manager.UpdateStatus();
                }
            }
        }

        void UpdateStatus()
        {
            if (Manager == null) return;
            int bound = 0;
            string missing = "";
            for (int i = 0; i < actors.Length; i++)
            {
                if (!actors[i]) continue;
                if (actors[i].IsConnected) bound++;
                else if (Manager is PhysicalCubes && i < CubeIds.Length) missing += " " + CubeIds[i];
            }
            Status = bound > 0 ? $"{bound} connected" : "No cubes connected";
            if (missing.Length > 0) Status += "\nLooking for" + missing;
        }

        public void Disconnect()
        {
            reconnect = false;
            var session = Manager;
            Manager = null;
            Status = "Disconnected";
            foreach (var actor in actors)
                if (actor) actor.Unbind();
            if (session == null) return;
            session.DisconnectAll();
            CubeNavigator.ClearGNavigators();
        }

        public void StopAll()
        {
            foreach (var actor in actors)
                if (actor) actor.Stop();
        }

        void Update()
        {
            if (!board) return;
            if (!lastRect.Equals(board.Rect) || lastMargin != board.margin ||
                lastBoardMatrix != board.transform.localToWorldMatrix)
                RefreshObstacles();

            var session = Manager;
            if (session == null) return;
            bool missing = false;
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                if (!actor || actor.IsConnected) continue;
                if (i < CubeIds.Length) missing = true;
                if (actor.Cube == null) continue;
                actor.Unbind();
                UpdateStatus();
            }
            if (missing && session is PhysicalCubes && !scanning && Time.unscaledTime >= nextScan)
                ConnectAsync(session, retry: true).Forget();

            // Keep every live cube's state current, including stationary peers.
            foreach (var nav in session.navigators)
            {
                if (!nav.cube.isConnected) continue;
                nav.Update();
                nav.ClearOther();
                foreach (var peer in actors)
                    if (peer && peer.HasPosition && peer.IsConnected) nav.AddOther(peer.Navigator);
            }
            foreach (var actor in actors)
                if (actor && session.IsControllable(actor.Cube)) actor.Movement.Tick();
        }

        internal void Register(ToioObstacle obstacle)
        {
            obstacles.Add(obstacle);
            RefreshObstacles();
        }

        internal void Unregister(ToioObstacle obstacle)
        {
            obstacles.Remove(obstacle);
            RefreshObstacles();
        }

        public void RefreshObstacles()
        {
            if (!board) return;
            lastRect = board.Rect;
            lastMargin = board.margin;
            lastBoardMatrix = board.transform.localToWorldMatrix;
            foreach (var actor in actors)
                if (actor) actor.SyncVisual();
            if (Manager == null) return;
            var walls = new List<Wall>();
            foreach (var obstacle in obstacles)
                if (obstacle) obstacle.AddWalls(board, walls);
            foreach (var nav in Manager.navigators)
            {
                nav.handle.SetBorderRect(lastRect, Mathf.Max(0, lastMargin));
                nav.ClearWall();
                // HLAvoid already expands each wall by the navigator's clearance.
                nav.AddBorder(Mathf.Max(0, lastMargin - (int)nav.avoid.margin), lastRect);
                nav.AddWall(walls);
            }
        }
    }
}
