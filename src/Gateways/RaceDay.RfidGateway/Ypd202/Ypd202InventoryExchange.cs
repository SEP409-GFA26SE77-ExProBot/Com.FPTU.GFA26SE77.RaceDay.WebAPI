namespace RaceDay.RfidGateway.Ypd202;

/// <summary>
/// Một lệnh inventory 0x22. Frame đã nằm trong bộ đệm trước lệnh mới bị bỏ
/// để EPC của lượt trước không đi vào lượt sau.
/// </summary>
public static class Ypd202InventoryExchange
{
    /// <summary>Thời gian chờ tối đa cho một lượt inventory. Không phụ thuộc nhịp đọc.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromMilliseconds(2500);

    /// <summary>Thời gian chờ frame kế tiếp sau khi đã có frame đầu. Không phụ thuộc nhịp đọc.</summary>
    public static readonly TimeSpan FrameGap = TimeSpan.FromMilliseconds(600);

    public static async Task<Ypd202InventoryResult> ReadAsync(
        Stream stream,
        List<byte> pending,
        TimeSpan budget,
        Func<bool> dataAvailable,
        CancellationToken cancellationToken,
        bool holdFirstValidEpc = false)
    {
        await DiscardStaleAsync(stream, pending, dataAvailable, cancellationToken);
        var frame = Ypd202Protocol.BuildFrame(Ypd202Protocol.HostType, Ypd202Protocol.InventoryCommand, []);
        await stream.WriteAsync(frame, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        var observations = new List<Ypd202TagObservation>();
        var validEpcFrames = 0;
        var budgetMs = (int)Math.Clamp(budget.TotalMilliseconds, 0, 60_000);
        if (budgetMs <= 0)
        {
            throw new TimeoutException("Không có phản hồi inventory. Trạng thái đầu đọc không xác định.");
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var gotAnyResponse = false;
        while (watch.ElapsedMilliseconds < budgetMs)
        {
            var remaining = budgetMs - (int)watch.ElapsedMilliseconds;
            if (gotAnyResponse)
            {
                remaining = Math.Min((int)FrameGap.TotalMilliseconds, remaining);
            }

            if (remaining <= 0)
            {
                break;
            }

            Ypd202Frame parsed;
            try
            {
                parsed = await ReceiveFrameAsync(stream, pending, remaining, cancellationToken);
            }
            catch (TimeoutException) when (gotAnyResponse)
            {
                break;
            }

            gotAnyResponse = true;
            if (parsed.Type == 0x01 && parsed.Command == 0xFF)
            {
                var error = parsed.Payload.Length > 0 ? parsed.Payload[0] : (byte)0;
                if (error == 0x15)
                {
                    return new Ypd202InventoryResult(observations, "Confirmed", validEpcFrames, "code-0x15");
                }

                throw new IOException($"Inventory error 0x{error:X2}");
            }

            if (parsed.Type == 0x02 && parsed.Command == Ypd202Protocol.InventoryCommand)
            {
                var tag = Ypd202Protocol.ParseTag(parsed.Payload);
                if (tag is not null)
                {
                    validEpcFrames++;
                    observations.Add(tag);
                    if (holdFirstValidEpc)
                    {
                        // Phiên gán giữ EPC đầu tiên ngay khi frame đã xác thực.
                        // Không chờ frame sau và không áp FrameGap.
                        return new Ypd202InventoryResult(observations, "Confirmed", validEpcFrames, "first-epc");
                    }
                }

                continue;
            }

            if (parsed.Type == 0x01 && parsed.Command == Ypd202Protocol.InventoryCommand)
            {
                if (parsed.Payload.Length > 0 && parsed.Payload[0] != 0x00)
                {
                    throw new IOException($"Inventory status 0x{parsed.Payload[0]:X2}");
                }

                return new Ypd202InventoryResult(observations, "Confirmed", validEpcFrames, "end-frame");
            }

            throw new IOException($"Unexpected inventory frame: T=0x{parsed.Type:X2}, C=0x{parsed.Command:X2}");
        }

        if (!gotAnyResponse)
        {
            throw new TimeoutException("Không có phản hồi inventory. Trạng thái đầu đọc không xác định.");
        }

        // Đã có frame rồi im hết khoảng chờ frame. Không phải im hoàn toàn, frame hỏng hay TCP đóng.
        return new Ypd202InventoryResult(observations, "Unconfirmed", validEpcFrames, "gap");
    }

    private static async Task DiscardStaleAsync(
        Stream stream,
        List<byte> pending,
        Func<bool> dataAvailable,
        CancellationToken cancellationToken)
    {
        pending.Clear();
        var dropped = 0;
        var buffer = new byte[1024];
        while (dataAvailable())
        {
            var count = await stream.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (count == 0)
            {
                throw new IOException("Đầu đọc đã đóng kết nối TCP.");
            }

            dropped += count;
            if (dropped > 16384)
            {
                throw new IOException("Bộ đệm nhận RFID quá lớn.");
            }
        }
    }

    private static async Task<Ypd202Frame> ReceiveFrameAsync(
        Stream stream,
        List<byte> pending,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var buffer = new byte[1024];
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            if (Ypd202Protocol.TryTakeFrame(pending, out var parsed))
            {
                return parsed!;
            }

            var remaining = Math.Max(1, timeoutMs - (int)watch.ElapsedMilliseconds);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(remaining);
            int count;
            try
            {
                count = await stream.ReadAsync(buffer.AsMemory(), timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (count == 0)
            {
                throw new IOException("Đầu đọc đã đóng kết nối TCP.");
            }

            pending.AddRange(buffer.AsSpan(0, count).ToArray());
            if (pending.Count > 16384)
            {
                throw new IOException("Bộ đệm nhận RFID quá lớn.");
            }
        }

        throw new TimeoutException("Không nhận được khung hợp lệ từ đầu đọc RFID.");
    }
}
