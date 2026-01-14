// 장비에 대한 동작 구현 (L1 장비 시뮬레이터)
// TCP/IP 의 Server로 구현
using System;
using System.Net;
using System.Net.Sockets;  // TCP/IP
using System.Threading;    // 멀티스레딩

class Program
{
    static void Main()
    {
        TcpListener server = new TcpListener(IPAddress.Any, 5006);
        server.Start();
        Console.WriteLine("[L1 장비 가동] 수집기 접속 대기 중... (Port : 5006)");

        while (true)
        {
            using (TcpClient client = server.AcceptTcpClient())
            using (NetworkStream stream = client.GetStream())
            {
                Console.WriteLine($"수집기(L2)가 접속 되었습니다. Remote={client.Client.RemoteEndPoint}");
                RunDeviceLoop(client, stream);
            }
            Console.WriteLine("수집기 연결이 종료 되었습니다. 다시 대기 합니다.");
        }
    }

    static void RunDeviceLoop(TcpClient client, NetworkStream stream)
    {
        Random rand = new Random();
        int tick = 0;

        // ✅ 추가: 작업지시(목표수량) 저장
        int targetQty = 0;
        int producedQty = 0;

        // ✅ 추가: L2 -> L1 작업지시 수신 쓰레드
        Thread recvThread = new Thread(() =>
        {
            try
    {
        while (client.Connected)
        {
            // ✅ 데이터가 없으면 잠깐 쉬고 다시 확인 (블로킹/꼬임 방지)
            if (!stream.DataAvailable)
            {
                Thread.Sleep(50);
                continue;
            }

            // ✅ 7바이트 명령 패킷 읽기
            byte[] cmd = ReadExact(stream, 7);
            if (cmd == null) return;

            // ✅ 패킷 검증
            if (cmd.Length != 7) continue;
            if (cmd[0] != 0x02 || cmd[6] != 0x03) continue;

            byte cmdType = cmd[1];
            int val = BitConverter.ToInt32(cmd, 2);

            // ✅ 작업지시 수신 (현재 L2가 0x20으로 보낸다는 가정 유지)
            if (cmdType == 0x20)
            {
                targetQty = val;
                // producedQty = 0;

                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"[L2 -> L1] 작업지시 수신: 진행 {producedQty}/{targetQty}");
                Console.ResetColor();
            }
            else
            {
                // 디버깅용: 예상치 못한 명령 타입 확인
                Console.WriteLine($"[L2 -> L1] 알 수 없는 명령: {cmdType:X2}, val={val}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[L1 recvThread] 수신 예외: {ex.Message}");
    }
        });

        recvThread.IsBackground = true;
        recvThread.Start();

        try
        {
            while (client.Connected)
            {
                tick++;

                byte msgType = 0x10; // 온도
                int value = rand.Next(20, 90);

                // ✅ 변경(최소): 작업지시(targetQty)가 있을 때만 생산실적 발생
                if (targetQty > 0 && producedQty < targetQty && tick % 5 == 0)
                {
                    msgType = 0x20;  // 생산 실적
                    value = (rand.NextDouble() > 0.1) ? 1 : 0;
                    producedQty++;
                    Console.ForegroundColor = ConsoleColor.Cyan;
                    Console.WriteLine($"[L1 생산] 진행 {producedQty}/{targetQty}  | 결과={(value == 1 ? "OK" : "NG")}");
                    Console.ResetColor();
                }

                byte[] packet = CreatePacket(msgType, value);
                stream.Write(packet, 0, packet.Length);

                Console.WriteLine($"[L1 -> L2] 송신: {msgType:X} | 값: {value}");

                Thread.Sleep(1000);
            }
        }
        catch
        {
            Console.WriteLine("연결이 끊어짐.");
        }
    }

    static byte[] CreatePacket(byte type, int val)
    {
        byte[] packet = new byte[7];
        packet[0] = 0x02; // STX
        packet[1] = type;
        Array.Copy(BitConverter.GetBytes(val), 0, packet, 2, 4);
        packet[6] = 0x03; // ETX
        return packet;
    }

    // ✅ 추가: 스트림에서 size 바이트를 정확히 읽는 함수(패킷 단위 보장)
    static byte[] ReadExact(NetworkStream stream, int size)
    {
        byte[] buffer = new byte[size];
        int read = 0;

        while (read < size)
        {
            int r = stream.Read(buffer, read, size - read);
            if (r == 0) return null; // 연결 종료
            read += r;
        }

        return buffer;
    }
}