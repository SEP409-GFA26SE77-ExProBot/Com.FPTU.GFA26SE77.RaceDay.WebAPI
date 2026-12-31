using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Application.Users.DeleteUser;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Infrastructure.Identity;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Domain.Exceptions;
using SkiaSharp;

namespace RaceDay.Modules.Iam.UnitTests.Application;

/// <summary>Ảnh giấy tờ trong hồ sơ: đọc QR trên CCCD, mã hóa, thay và xóa. Ảnh trong test được vẽ ra, không phải thẻ thật.</summary>
public sealed class IdentityPhotoTests
{
    private const string CardText = "079198004321|271234567|Nguyễn Thị Ánh Tuyết|05021998|Nữ|12 Lê Lợi, Quận 1, TP. Hồ Chí Minh|12082021";

    [Fact]
    public async Task Card_qr_with_a_vietnamese_name_returns_four_fields_and_keeps_nothing_else()
    {
        var h = new Harness();

        var result = await h.UploadAsync(Card(CardText));

        Assert.True(result.QrDetected);
        Assert.Equal(new IdentityPhotoFieldsDto("079198004321", "Nguyễn Thị Ánh Tuyết", new DateOnly(1998, 2, 5), GenderDto.Female), result.Fields);
        Assert.Equal(("079198004321", "Nguyễn Thị Ánh Tuyết", new DateOnly(1998, 2, 5), Gender.Female),
            (h.Photo!.QrIdNumber, h.Photo.QrFullName, h.Photo.QrDateOfBirth, h.Photo.QrGender));
        Assert.Equal((IdentityPhoto.CurrentConsentVersion, h.Photo.UploadedAtUtc), (h.Photo.ConsentVersion, h.Photo.ConsentAtUtc));
        h.Users.DidNotReceiveWithAnyArgs().Update(default!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://example.com/khong-phai-cccd")]
    [InlineData("123456789|x|Tên|01011990|Nam|a|b")]
    public async Task Card_without_a_card_qr_is_saved_and_returns_no_fields(string? qr)
    {
        var h = new Harness();

        var result = await h.UploadAsync(Card(qr));

        Assert.False(result.QrDetected);
        Assert.Null(result.Fields);
        Assert.False(h.Photo!.HasQr);
        Assert.Single(h.Files.Items);
    }

    [Theory]
    [InlineData("passport", false)]
    [InlineData("cccd", true)]
    public async Task Passport_and_guardian_document_are_saved_without_reading_the_qr(string documentType, bool guardian)
    {
        var h = new Harness();

        var result = await h.UploadAsync(Card(CardText), documentType, guardian);

        Assert.Null(result.QrDetected);
        Assert.Null(result.Fields);
        Assert.Equal((documentType, guardian, false), (h.Photo!.DocumentType, h.Photo.IsGuardianDocument, h.Photo.HasQr));
    }

    [Theory]
    [InlineData("no-consent", "đồng ý")]
    [InlineData("cmnd", "không nhận CMND")]
    [InlineData("no-type", "không nhận CMND")]
    [InlineData("pdf", "JPG hoặc PNG")]
    [InlineData("html-named-jpg", "JPG hoặc PNG")]
    [InlineData("too-big", "5 MB")]
    [InlineData("empty", "5 MB")]
    [InlineData("broken", "Không mở được ảnh")]
    [InlineData("too-many-pixels", "Không mở được ảnh")]
    public async Task Invalid_upload_is_refused_and_nothing_is_stored(string kind, string message)
    {
        var h = new Harness();
        var jpeg = Card(null);
        var file = kind switch
        {
            "pdf" => "%PDF-1.7 ..."u8.ToArray(),
            "html-named-jpg" => "<html><script>alert(1)</script>"u8.ToArray(),
            "too-big" => [.. jpeg, .. new byte[IdentityPhotoPolicy.MaxBytes]],
            "empty" => [],
            "broken" => [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4],
            "too-many-pixels" => HugePng(),
            _ => jpeg
        };

        var error = await Assert.ThrowsAsync<DomainException>(() => h.UploadAsync(file,
            kind == "no-type" ? null : kind == "cmnd" ? "cmnd" : "cccd", consent: kind != "no-consent"));

        Assert.Contains(message, error.Message);
        Assert.Null(h.Photo);
        Assert.Empty(h.Files.Items);
    }

    [Fact]
    public async Task File_in_storage_is_encrypted_and_opens_only_with_the_right_key_and_name()
    {
        var h = new Harness();
        await h.UploadAsync(Card(CardText));
        var (key, stored) = Assert.Single(h.Files.Items);

        Assert.StartsWith("identity-photos/", key);
        Assert.False(IdentityPhotoPolicy.IsJpegOrPng(stored));
        Assert.DoesNotContain("JFIF", Encoding.Latin1.GetString(stored));
        var opened = await h.Query.ReadAsync(h.User.Id);
        Assert.True(IdentityPhotoPolicy.IsJpegOrPng(opened));

        h.Files.Items["identity-photos/other"] = stored;
        await Assert.ThrowsAsync<DomainException>(() => h.Store.ReadAsync("identity-photos/other"));
        stored[^1] ^= 1;
        await Assert.ThrowsAsync<DomainException>(() => h.Store.ReadAsync(key));
        stored[^1] ^= 1;
        h.Settings[IdentityPhotoStore.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var wrongKey = await Assert.ThrowsAsync<DomainException>(() => h.Store.ReadAsync(key));
        Assert.Equal(IdentityPhotoStore.UnavailableCode, wrongKey.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("c2hvcnQ=")]
    public async Task Missing_or_short_key_refuses_the_upload(string? key)
    {
        var h = new Harness();
        h.Settings[IdentityPhotoStore.KeySetting] = key;

        var error = await Assert.ThrowsAsync<DomainException>(() => h.UploadAsync(Card(null)));

        Assert.Equal(IdentityPhotoStore.UnavailableCode, error.Code);
        Assert.Empty(h.Files.Items);
        Assert.Null(h.Photo);
    }

    [Fact]
    public async Task Replacing_the_photo_uses_a_new_name_and_deletes_the_old_file()
    {
        var h = new Harness();
        await h.UploadAsync(Card(CardText));
        var oldKey = h.Photo!.StorageKey;

        await h.UploadAsync(Card(null), "passport");

        Assert.NotEqual(oldKey, h.Photo.StorageKey);
        Assert.Equal(h.Photo.StorageKey, Assert.Single(h.Files.Items).Key);
        Assert.Equal(("passport", false, null, null), (h.Photo.DocumentType, h.Photo.HasQr, h.Photo.QrFullName, h.Photo.QrDateOfBirth));
    }

    [Fact]
    public async Task Failed_save_removes_the_new_file_and_keeps_the_old_one()
    {
        var h = new Harness();
        await h.UploadAsync(Card(null));
        var oldKey = h.Photo!.StorageKey;
        h.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns<int>(_ => throw new InvalidOperationException("db"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => h.UploadAsync(Card(null)));

        Assert.Equal(oldKey, Assert.Single(h.Files.Items).Key);
    }

    [Fact]
    public async Task Admin_delete_removes_the_file_the_row_and_writes_an_audit_record()
    {
        var h = new Harness();
        await h.UploadAsync(Card(CardText));
        var admin = Guid.NewGuid();
        h.Current.UserId.Returns(admin);
        var bus = Substitute.For<IEventBus>();
        var handler = new DeleteIdentityPhotoCommandHandler(h.Current, h.Photos, h.Store, h.UnitOfWork, bus);

        await handler.Handle(new DeleteIdentityPhotoCommand(h.User.Id), default);

        Assert.Null(h.Photo);
        Assert.Empty(h.Files.Items);
        await bus.Received(1).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e => e.Action == "IdentityPhotoDeleted"
            && e.ActorUserId == admin && e.ResourceId == h.User.Id.ToString() && !e.PayloadJson.Contains("079198004321")),
            Arg.Any<CancellationToken>());
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new DeleteIdentityPhotoCommand(h.User.Id), default));
    }

    [Fact]
    public async Task Deleting_the_account_deletes_the_file()
    {
        var h = new Harness();
        await h.UploadAsync(Card(null));

        await new DeleteUserCommandHandler(h.Users, h.UnitOfWork, Substitute.For<IEventBus>(), h.Photos, h.Store)
            .Handle(new DeleteUserCommand(h.User.Id), default);

        Assert.Empty(h.Files.Items);
        h.Users.Received(1).Remove(h.User);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Phone_photo_is_stored_upright_without_exif(int orientation)
    {
        // Ảnh gốc 40x20 sau khi xoay đúng chiều: đỏ ở góc trên trái, xanh lá góc trên phải, xanh dương góc dưới trái.
        var file = WithExif(Quadrants(orientation), orientation);

        var image = new IdentityImageReader().Read(file, readCardQr: false);

        using var stored = SKBitmap.Decode(image!.Jpeg);
        Assert.Equal((400, 200), (stored.Width, stored.Height));
        Assert.Equal("red", Name(stored.GetPixel(50, 50)));
        Assert.Equal("green", Name(stored.GetPixel(350, 50)));
        Assert.Equal("blue", Name(stored.GetPixel(50, 150)));
        Assert.Equal("white", Name(stored.GetPixel(350, 150)));
        Assert.DoesNotContain("Exif", Encoding.Latin1.GetString(image.Jpeg));
    }

    [Theory]
    [InlineData(4000, 2500, 2000, 1250)]
    [InlineData(1500, 1000, 1500, 1000)]
    public void Stored_photo_is_at_most_two_thousand_pixels(int width, int height, int storedWidth, int storedHeight)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.White);

        var image = new IdentityImageReader().Read(Encode(bitmap, SKEncodedImageFormat.Png), readCardQr: true);

        using var stored = SKBitmap.Decode(image!.Jpeg);
        Assert.Equal((storedWidth, storedHeight), (stored.Width, stored.Height));
    }

    [Theory]
    [InlineData("079198004321|271234567|Nguyễn Văn A|05021998|Nam|x|12082021", "Nguyễn Văn A", "1998-02-05", Gender.Male)]
    [InlineData("079198004321||  Lê Thị B |31021998|Nữ||", "Lê Thị B", null, Gender.Female)]
    [InlineData("079198004321|||05021998|Khác", null, "1998-02-05", null)]
    public void Parser_keeps_every_field_it_can_read(string text, string? name, string? birth, Gender? gender)
        => Assert.Equal(new IdentityCardFields("079198004321", name, birth is null ? null : DateOnly.Parse(birth), gender),
            IdentityCardQrReader.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("079198004321")]
    [InlineData("07919800432|x|A|05021998|Nam|x|y")]
    [InlineData("https://a.vn/079198004321|b|c|d|e")]
    public void Parser_ignores_other_qr_codes(string? text) => Assert.Null(IdentityCardQrReader.Parse(text));

    private static string Name(SKColor c) => (c.Red > 128, c.Green > 128, c.Blue > 128) switch
    {
        (true, false, false) => "red",
        (false, true, false) => "green",
        (false, false, true) => "blue",
        (true, true, true) => "white",
        _ => c.ToString()
    };

    /// <summary>Bốn góc màu của một ảnh đứng 400x200, được xếp lại như cảm biến lưu ảnh với mã EXIF tương ứng.</summary>
    private static byte[] Quadrants(int orientation)
    {
        var sideways = orientation >= 5;
        using var bitmap = new SKBitmap(sideways ? 200 : 400, sideways ? 400 : 200);
        for (var x = 0; x < bitmap.Width; x++)
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                // Điểm (x, y) của file nằm ở (ux, uy) khi xem đúng chiều, theo định nghĩa của thẻ Orientation.
                var (ux, uy) = orientation switch
                {
                    1 => (x, y),
                    2 => (399 - x, y),
                    3 => (399 - x, 199 - y),
                    4 => (x, 199 - y),
                    5 => (y, x),
                    6 => (399 - y, x),
                    7 => (399 - y, 199 - x),
                    _ => (y, 199 - x)
                };
                bitmap.SetPixel(x, y, (ux < 200, uy < 100) switch
                {
                    (true, true) => SKColors.Red,
                    (false, true) => new SKColor(0, 255, 0),
                    (true, false) => SKColors.Blue,
                    _ => SKColors.White
                });
            }
        }

        return Encode(bitmap, SKEncodedImageFormat.Jpeg);
    }

    private static byte[] WithExif(byte[] jpeg, int orientation)
    {
        byte[] exif = [.. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];
        var length = exif.Length + 2;
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif, .. jpeg.AsSpan(2)];
    }

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var data = bitmap.Encode(format, 92);
        return data.ToArray();
    }

    private static byte[] HugePng()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(6000, 4200, SKColorType.Gray8, SKAlphaType.Opaque));
        return Encode(bitmap, SKEncodedImageFormat.Png);
    }

    /// <summary>Mặt trước thẻ 1600x1009 với QR ở góc phải phía trên, như CCCD gắn chip.</summary>
    private static byte[] Card(string? qrText)
    {
        using var bitmap = new SKBitmap(1600, 1009);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(214, 232, 226));
        using var dark = new SKPaint { Color = SKColors.DarkSlateGray };
        canvas.DrawRect(80, 380, 380, 500, dark);
        if (qrText is not null)
        {
            using var code = new ZXingCpp.Barcode(Encoding.UTF8.GetBytes(qrText), new ZXingCpp.CreatorOptions(ZXingCpp.BarcodeFormat.QRCode, ""));
            using var image = code.ToImage(new ZXingCpp.WriterOptions { Scale = 1, AddQuietZones = true });
            var pixels = image.ToArray();
            const int cell = 4;
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    using var paint = new SKPaint { Color = pixels[y * image.Width + x] < 128 ? SKColors.Black : SKColors.White };
                    canvas.DrawRect(1540 - image.Width * cell + x * cell, 60 + y * cell, cell, cell, paint);
                }
            }
        }

        return Encode(bitmap, SKEncodedImageFormat.Jpeg);
    }

    private sealed class Harness
    {
        public Dictionary<string, string?> Settings { get; } = new()
        {
            [IdentityPhotoStore.KeySetting] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        };
        public User User { get; } = User.Create("runner@test.local", "runner", "hash", "Runner", Guid.NewGuid());
        public IdentityPhoto? Photo { get; private set; }
        public MemoryStorage Files { get; } = new();
        public ICurrentUserAccessor Current { get; } = Substitute.For<ICurrentUserAccessor>();
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IIdentityPhotoRepository Photos { get; } = Substitute.For<IIdentityPhotoRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IdentityPhotoStore Store => new(new ConfigurationBuilder().AddInMemoryCollection(Settings).Build(), Files,
            NullLogger<IdentityPhotoStore>.Instance);
        public IdentityPhotoQuery Query => new(Photos, Store);

        public Harness()
        {
            Current.UserId.Returns(User.Id);
            Users.GetByIdAsync(User.Id, Arg.Any<CancellationToken>()).Returns(User);
            Photos.GetAsync(User.Id, Arg.Any<CancellationToken>()).Returns(_ => Photo);
            Photos.When(p => p.Add(Arg.Any<IdentityPhoto>())).Do(call => Photo = call.Arg<IdentityPhoto>());
            Photos.When(p => p.Remove(Arg.Any<IdentityPhoto>())).Do(_ => Photo = null);
        }

        public Task<IdentityPhotoUploadDto> UploadAsync(byte[] file, string? documentType = "cccd", bool guardian = false, bool consent = true)
            => new UploadIdentityPhotoCommandHandler(Current, Users, Photos, Store, new IdentityImageReader(), UnitOfWork,
                    NullLogger<UploadIdentityPhotoCommandHandler>.Instance)
                .Handle(new UploadIdentityPhotoCommand(file, documentType, guardian, consent), default);
    }

    private sealed class MemoryStorage : IPrivateByteStorage
    {
        public Dictionary<string, byte[]> Items { get; } = [];

        public Task PutAsync(string key, byte[] data, string mime, CancellationToken ct)
        {
            Items[key] = data;
            return Task.CompletedTask;
        }

        public Task<byte[]?> ReadAsync(string key, CancellationToken ct) => Task.FromResult(Items.GetValueOrDefault(key));

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            Items.Remove(key);
            return Task.CompletedTask;
        }
    }
}
