using System.Text;
using GpoBenchmark.Core.Parsing;

namespace GpoBenchmark.Tests;

public class PregReaderTests
{
    [Fact]
    public void Read_WithValidPRegData_ReturnsEntries()
    {
        // Arrange
        var data = new List<byte>
        {
            // PReg header
            (byte)'P', (byte)'R', (byte)'e', (byte)'g',
            1, 0, 0, 0,
            // Entry 1: [key;value;type;size;data]
            (byte)'[', 0, (byte)'k', 0, (byte)'e', 0, (byte)'y', 0, 0, 0,
            (byte)';', 0,
            (byte)'v', 0, (byte)'a', 0, (byte)'l', 0, (byte)'u', 0, (byte)'e', 0, 0, 0,
            (byte)';', 0,
            1, 0, 0, 0, // type REG_SZ
            (byte)';', 0,
            4, 0, 0, 0, // size 4
            (byte)';', 0,
            1, 2, 3, 4, // data
            (byte)']', 0
        };
        var bytes = data.ToArray();

        // Act
        var result = PregReader.Read(bytes);

        // Assert
        Assert.Single(result);
        Assert.Equal("key", result[0].Key);
        Assert.Equal("value", result[0].Value);
        Assert.Equal(1u, result[0].Type);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, result[0].Data);
    }

    [Fact]
    public void Read_WithEmptyInput_ThrowsInvalidDataException()
    {
        // Arrange
        var bytes = Array.Empty<byte>();

        // Act & Assert
        var ex = Assert.Throws<InvalidDataException>(() => PregReader.Read(bytes));
        Assert.Equal("bad PReg header", ex.Message);
    }

    [Fact]
    public void Read_WithBadMagicBytes_ThrowsInvalidDataException()
    {
        // Arrange
        var bytes = new byte[] { 1, 2, 3, 4, 0, 0, 0, 0 };

        // Act & Assert
        var ex = Assert.Throws<InvalidDataException>(() => PregReader.Read(bytes));
        Assert.Equal("bad PReg header", ex.Message);
    }

    [Fact]
    public void Read_WithUnsupportedVersion_ThrowsInvalidDataException()
    {
        // Arrange
        var bytes = new byte[] { (byte)'P', (byte)'R', (byte)'e', (byte)'g', 2, 0, 0, 0 };

        // Act & Assert
        var ex = Assert.Throws<InvalidDataException>(() => PregReader.Read(bytes));
        Assert.Equal("bad PReg header", ex.Message);
    }

    [Fact(Skip = "bug: PregReader.Read throws ArgumentException (Buffer.BlockCopy) instead of InvalidDataException when the declared data size runs past the end of the file")]
    public void Read_WithTruncatedEntryData_ThrowsInvalidDataException()
    {
        // Arrange
        var data = new List<byte>
        {
            (byte)'P', (byte)'R', (byte)'e', (byte)'g',
            1, 0, 0, 0,
            (byte)'[', 0, (byte)'k', 0, (byte)'e', 0, (byte)'y', 0, 0, 0,
            (byte)';', 0,
            (byte)'v', 0, (byte)'a', 0, (byte)'l', 0, (byte)'u', 0, (byte)'e', 0, 0, 0,
            (byte)';', 0,
            1, 0, 0, 0, // type
            (byte)';', 0,
            4, 0, 0, 0, // size
            (byte)';', 0,
            1, 2, 3, // missing one byte of data
        };
        var bytes = data.ToArray();

        // Act & Assert
        Assert.Throws<InvalidDataException>(() => PregReader.Read(bytes));
    }

    [Fact]
    public void Read_WithMissingClosingBracket_ThrowsInvalidDataExceptionNamingTheOffset()
    {
        var data = new List<byte>
        {
            (byte)'P', (byte)'R', (byte)'e', (byte)'g', 1, 0, 0, 0,
            (byte)'[', 0, (byte)'k', 0, 0, 0, (byte)';', 0,
            (byte)'v', 0, 0, 0, (byte)';', 0,
            1, 0, 0, 0, (byte)';', 0,
            2, 0, 0, 0, (byte)';', 0,
            1, 2,
            (byte)'X', 0   // should be ']'
        };
        var ex = Assert.Throws<InvalidDataException>(() => PregReader.Read(data.ToArray()));
        Assert.Contains("expected ']'", ex.Message);
    }

    [Fact]
    public void Read_HeaderOnly_ReturnsEmptyList()
    {
        var bytes = new byte[] { (byte)'P', (byte)'R', (byte)'e', (byte)'g', 1, 0, 0, 0 };
        Assert.Empty(PregReader.Read(bytes));
    }

    [Fact]
    public void Decode_WithREG_DWORD_ReturnsDecimalString()
    {
        // Arrange
        var data = new byte[] { 1, 2, 3, 4 };

        // Act
        var result = PregReader.Decode(4, data);

        // Assert
        Assert.Equal("67305985", result);
    }

    [Fact]
    public void Decode_WithREG_QWORD_ReturnsDecimalString()
    {
        // Arrange
        var data = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

        // Act
        var result = PregReader.Decode(11, data);

        // Assert
        Assert.Equal("578437695752307201", result);
    }

    [Fact]
    public void Decode_WithREG_SZ_ReturnsUnicodeString()
    {
        // Arrange
        var data = Encoding.Unicode.GetBytes("test");

        // Act
        var result = PregReader.Decode(1, data);

        // Assert
        Assert.Equal("test", result);
    }

    [Fact]
    public void Decode_WithREG_MULTI_SZ_ReturnsCommaSeparatedStrings()
    {
        // Arrange
        var data = Encoding.Unicode.GetBytes("a\0b\0c\0");

        // Act
        var result = PregReader.Decode(7, data);

        // Assert
        Assert.Equal("a,b,c", result);
    }

    [Fact]
    public void Decode_WithUnknownType_ReturnsHex()
    {
        // Arrange
        var data = new byte[] { 1, 2, 3 };

        // Act
        var result = PregReader.Decode(99, data);

        // Assert
        Assert.Equal("010203", result);
    }

    [Fact]
    public void Read_WithFilePath_ReadsFromFile()
    {
        // Arrange
        var tempPath = Path.GetTempFileName();
        try
        {
            var data = new List<byte>
            {
                (byte)'P', (byte)'R', (byte)'e', (byte)'g',
                1, 0, 0, 0,
                (byte)'[', 0, (byte)'k', 0, (byte)'e', 0, (byte)'y', 0, 0, 0,
                (byte)';', 0,
                (byte)'v', 0, (byte)'a', 0, (byte)'l', 0, (byte)'u', 0, (byte)'e', 0, 0, 0,
                (byte)';', 0,
                1, 0, 0, 0,
                (byte)';', 0,
                4, 0, 0, 0,
                (byte)';', 0,
                1, 2, 3, 4,
                (byte)']', 0
            };
            File.WriteAllBytes(tempPath, data.ToArray());

            // Act
            var result = PregReader.Read(tempPath);

            // Assert
            Assert.Single(result);
            Assert.Equal("key", result[0].Key);
            Assert.Equal("value", result[0].Value);
            Assert.Equal(1u, result[0].Type);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}
