namespace RaceDay.RfidGateway.Timing;

/// <summary>Một lần bấm Đọc thẻ trên máy, không tạo read request trên WebAPI.</summary>
public sealed record LocalAssignmentOrder(Guid RequestId, Guid RegistrationId, string ReaderId);
