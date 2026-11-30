using WowLookup.Core.Lua;

namespace WowLookup.Core.Tests;

public class LuaDataReaderTests
{
    [Fact]
    public void Reads_ns_assignments_and_skips_local_lines()
    {
        var data = LuaDataReader.Parse("""
            -- Data: a header comment
            local _, ns = ...
            ns.items = {[25]="Worn Shortsword",[35]="Bent Staff"}
            ns.meta = {version="2026-11-30.abc", cap=60}
            """);

        var items = Assert.IsType<LuaTable>(data["items"]);
        Assert.Equal("Worn Shortsword", items.String(25L));
        Assert.Equal("Bent Staff", items.String(35L));

        var meta = Assert.IsType<LuaTable>(data["meta"]);
        Assert.Equal("2026-11-30.abc", meta.String("version"));
        Assert.Equal(60L, meta.Long("cap"));
    }

    [Fact]
    public void Reads_lists_named_fields_and_nested_tables()
    {
        var value = (LuaTable)LuaDataReader.ParseValue("""{ {1429,"Elwynn Forest",2,10,"A"}, n="x", ["two words"]=true; }""");
        var first = Assert.IsType<LuaTable>(value[1L]);
        Assert.Equal(5, first.ListCount);
        Assert.Equal(1429L, first.Long(1L));
        Assert.Equal("Elwynn Forest", first.String(2L));
        Assert.Equal("x", value.String("n"));
        Assert.Equal(true, value["two words"]);
    }

    [Theory]
    [InlineData("42", 42L)]
    [InlineData("-7", -7L)]
    [InlineData("0x1F", 31L)]
    public void Reads_integers(string text, long expected)
    {
        Assert.Equal(expected, LuaDataReader.ParseValue(text));
    }

    [Theory]
    [InlineData("41.6", 41.6)]
    [InlineData("-0.5", -0.5)]
    [InlineData("1e3", 1000.0)]
    [InlineData(".25", 0.25)]
    public void Reads_decimals(string text, double expected)
    {
        Assert.Equal(expected, (double)LuaDataReader.ParseValue(text), 6);
    }

    [Fact]
    public void Reads_string_escapes()
    {
        Assert.Equal("Eric \"The Swift\"", LuaDataReader.ParseValue(@"""Eric \""The Swift\""""" ));
        Assert.Equal("it's", LuaDataReader.ParseValue(@"'it\'s'"));
        Assert.Equal("a\nb\tc\\", LuaDataReader.ParseValue(@"""a\nb\tc\\"""));
        Assert.Equal("Montañas", LuaDataReader.ParseValue(@"""Monta\195\177as"""));
        Assert.Equal("A", LuaDataReader.ParseValue(@"""\x41"""));
        Assert.Equal("é", LuaDataReader.ParseValue(@"""\u{E9}"""));
    }

    [Fact]
    public void Reads_unicode_text_as_is()
    {
        Assert.Equal("Shen'dralas · Montañas", LuaDataReader.ParseValue("\"Shen'dralas · Montañas\""));
    }

    [Fact]
    public void Reads_long_strings_and_block_comments()
    {
        // Built with explicit \n so the test reads the same whatever line endings the checkout uses.
        var data = LuaDataReader.Parse(
            "--[[ a block\ncomment ]]\n" +
            "ns.text = [[line one\nline two]]\n" +
            "--[==[ another ]==]\n" +
            "ns.level = [=[has ]] inside]=]\n");
        Assert.Equal("line one\nline two", data["text"]);
        Assert.Equal("has ]] inside", data["level"]);
    }

    [Fact]
    public void Reads_files_with_windows_line_endings()
    {
        var data = LuaDataReader.Parse("local _, ns = ...\r\nns.a = {[1]=\"x\",\r\n[2]=\"y\"}\r\n-- end\r\n");
        Assert.Equal(2, ((LuaTable)data["a"]).ListCount);
    }

    [Fact]
    public void Ignores_comments_between_values()
    {
        var value = (LuaTable)LuaDataReader.ParseValue("""
            { -- first
              [1]="a", -- second
              [2]="b"  -- last
            }
            """);
        Assert.Equal(2, value.ListCount);
    }

    [Fact]
    public void Nil_values_are_left_out()
    {
        var value = (LuaTable)LuaDataReader.ParseValue("{a=nil, b=false}");
        Assert.Null(value["a"]);
        Assert.Equal(false, value["b"]);
        Assert.Equal(1, value.Count);
    }

    [Fact]
    public void Code_is_refused_with_its_line_number()
    {
        var ex = Assert.Throws<FormatException>(() => LuaDataReader.Parse("ns.a = {}\nns.b = function() end", "Test.lua"));
        Assert.Contains("Test.lua, line 2", ex.Message);
    }

    [Fact]
    public void Unclosed_table_is_reported()
    {
        Assert.Throws<FormatException>(() => LuaDataReader.ParseValue("{1, 2"));
    }

    [Fact]
    public void Reads_a_byte_order_mark_at_the_start()
    {
        var data = LuaDataReader.Parse("﻿ns.x = 1");
        Assert.Equal(1L, data["x"]);
    }
}
