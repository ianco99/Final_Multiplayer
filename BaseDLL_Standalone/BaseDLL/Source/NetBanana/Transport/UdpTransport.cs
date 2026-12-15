using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace NetBanana.Transport
{
    [Transport(TransportKind.Udp)]
    internal sealed class UdpTransport : ITransport
    {
        private const int SIO_UDP_CONNRESET = -1744830452;
        private const int SERVER_CONNECTION_ID = 0;
        private const int RECEIVE_BUFFER_SIZE = 65536;
        private const int THREAD_JOIN_MILLISECONDS = 500;

        private readonly ConcurrentQueue<TransportEvent> incomingEvents;
        private readonly Dictionary<IPEndPoint, int> connectionIDByEndPoint;
        private readonly Dictionary<int, UdpRoute> routeByConnectionID;
        private readonly List<Socket> sockets;
        private readonly List<Thread> receiveThreads;
        private readonly object connectionsLock;

        private volatile bool isRunning;
        private bool isServer;
        private int nextConnectionID;

        public TransportKind Kind => TransportKind.Udp;
        public bool RequiresIntegrityCheck => true;

        public UdpTransport()
        {
            incomingEvents = new ConcurrentQueue<TransportEvent>();
            connectionIDByEndPoint = new Dictionary<IPEndPoint, int>();
            routeByConnectionID = new Dictionary<int, UdpRoute>();
            sockets = new List<Socket>();
            receiveThreads = new List<Thread>();
            connectionsLock = new object();
        }

        public void StartServer(int port)
        {
            isServer = true;
            nextConnectionID = SERVER_CONNECTION_ID + 1;
            List<IPAddress> localAddresses = CollectLocalAddresses();

            for (int i = 0; i < localAddresses.Count; i++)
            {
                CreateSocket(new IPEndPoint(localAddresses[i], port));
            }

            StartReceiving();
        }

        public void Connect(string address, int port)
        {
            isServer = false;
            Socket clientSocket = CreateSocket(new IPEndPoint(IPAddress.Any, 0));
            IPEndPoint serverEndPoint = new IPEndPoint(ResolveAddress(address), port);

            lock (connectionsLock)
            {
                connectionIDByEndPoint.Add(serverEndPoint, SERVER_CONNECTION_ID);
                routeByConnectionID.Add(SERVER_CONNECTION_ID, new UdpRoute(serverEndPoint, clientSocket));
            }

            incomingEvents.Enqueue(new TransportEvent(TransportEventKind.Connected, SERVER_CONNECTION_ID, null));
            StartReceiving();
        }

        public void Send(int connectionID, byte[] data)
        {
            UdpRoute route;

            lock (connectionsLock)
            {
                if (!routeByConnectionID.TryGetValue(connectionID, out route))
                    return;
            }

            if (isRunning)
                route.localSocket.SendTo(data, route.remoteEndPoint);
        }

        public void Disconnect(int connectionID)
        {
            bool wasConnected;

            lock (connectionsLock)
            {
                wasConnected = routeByConnectionID.TryGetValue(connectionID, out UdpRoute route);

                if (wasConnected)
                {
                    routeByConnectionID.Remove(connectionID);
                    connectionIDByEndPoint.Remove(route.remoteEndPoint);
                }
            }

            if (wasConnected)
                incomingEvents.Enqueue(new TransportEvent(TransportEventKind.Disconnected, connectionID, null));
        }

        public void Poll(List<TransportEvent> receivedEvents)
        {
            while (incomingEvents.TryDequeue(out TransportEvent transportEvent))
            {
                receivedEvents.Add(transportEvent);
            }
        }

        public void Close()
        {
            isRunning = false;

            for (int i = 0; i < sockets.Count; i++)
            {
                sockets[i].Close();
            }

            for (int i = 0; i < receiveThreads.Count; i++)
            {
                receiveThreads[i].Join(THREAD_JOIN_MILLISECONDS);
            }

            sockets.Clear();
            receiveThreads.Clear();
        }

        private Socket CreateSocket(IPEndPoint localEndPoint)
        {
            Socket localSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                localSocket.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null);

            localSocket.Bind(localEndPoint);
            sockets.Add(localSocket);
            return localSocket;
        }

        private void StartReceiving()
        {
            isRunning = true;

            for (int i = 0; i < sockets.Count; i++)
            {
                Socket localSocket = sockets[i];
                Thread receiveThread = new Thread(() => ReceiveLoop(localSocket));
                receiveThread.IsBackground = true;
                receiveThreads.Add(receiveThread);
                receiveThread.Start();
            }
        }

        private void ReceiveLoop(Socket localSocket)
        {
            byte[] buffer = new byte[RECEIVE_BUFFER_SIZE];

            while (isRunning)
            {
                EndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);
                int receivedBytes;

                try
                {
                    receivedBytes = localSocket.ReceiveFrom(buffer, ref remoteEndPoint);
                }
                catch (SocketException)
                {
                    if (!isRunning)
                        return;

                    continue;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }

                byte[] data = new byte[receivedBytes];
                Buffer.BlockCopy(buffer, 0, data, 0, receivedBytes);
                EnqueueData(localSocket, (IPEndPoint)remoteEndPoint, data);
            }
        }

        private void EnqueueData(Socket localSocket, IPEndPoint remoteEndPoint, byte[] data)
        {
            int connectionID;
            bool isNewConnection = false;

            lock (connectionsLock)
            {
                if (!connectionIDByEndPoint.TryGetValue(remoteEndPoint, out connectionID))
                {
                    if (!isServer)
                        return;

                    connectionID = nextConnectionID;
                    nextConnectionID++;
                    connectionIDByEndPoint.Add(remoteEndPoint, connectionID);
                    routeByConnectionID.Add(connectionID, new UdpRoute(remoteEndPoint, localSocket));
                    isNewConnection = true;
                }
            }

            if (isNewConnection)
                incomingEvents.Enqueue(new TransportEvent(TransportEventKind.Connected, connectionID, null));

            incomingEvents.Enqueue(new TransportEvent(TransportEventKind.Data, connectionID, data));
        }

        private static List<IPAddress> CollectLocalAddresses()
        {
            List<IPAddress> localAddresses = new List<IPAddress>();
            NetworkInterface[] networkInterfaces = NetworkInterface.GetAllNetworkInterfaces();

            for (int i = 0; i < networkInterfaces.Length; i++)
            {
                if (networkInterfaces[i].OperationalStatus != OperationalStatus.Up)
                    continue;

                foreach (UnicastIPAddressInformation unicastAddress in networkInterfaces[i].GetIPProperties().UnicastAddresses)
                {
                    if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork && !localAddresses.Contains(unicastAddress.Address))
                        localAddresses.Add(unicastAddress.Address);
                }
            }

            if (!localAddresses.Contains(IPAddress.Loopback))
                localAddresses.Add(IPAddress.Loopback);

            return localAddresses;
        }

        private static IPAddress ResolveAddress(string address)
        {
            if (IPAddress.TryParse(address, out IPAddress parsedAddress))
                return parsedAddress;

            IPAddress[] addresses = Dns.GetHostAddresses(address);

            for (int i = 0; i < addresses.Length; i++)
            {
                if (addresses[i].AddressFamily == AddressFamily.InterNetwork)
                    return addresses[i];
            }

            throw new ArgumentException($"Cannot resolve an IPv4 address for {address}");
        }

        private readonly struct UdpRoute
        {
            public readonly IPEndPoint remoteEndPoint;
            public readonly Socket localSocket;

            public UdpRoute(IPEndPoint remoteEndPoint, Socket localSocket)
            {
                this.remoteEndPoint = remoteEndPoint;
                this.localSocket = localSocket;
            }
        }
    }
}
