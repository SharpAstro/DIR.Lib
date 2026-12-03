using System;
using System.Linq;
using Shouldly;

namespace DIR.Lib.Tests;

/// <summary>InputKey.Menu is appended last, so no existing value moved.</summary>
public class InputKeyMenuTests
{
    [Fact]
    public void MenuIsTheLastMemberAndGraveKeepsItsValue()
    {
        var values = Enum.GetValues<InputKey>();
        values.Max().ShouldBe(InputKey.Menu);
        ((int)InputKey.Menu).ShouldBe((int)InputKey.Grave + 1);
    }

    // The published table, in value order from 0: a member inserted before another shifts every later value and fails here.
    private const string Table = "None Up Down Left Right Home End PageUp PageDown Enter Escape Tab Space Backspace Delete "
        + "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z D0 D1 D2 D3 D4 D5 D6 D7 D8 D9 F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 "
        + "Plus Minus Period Comma Slash Backslash Semicolon Quote BracketLeft BracketRight Grave Menu";

    [Fact]
    public void EveryMemberKeepsItsNameToValueNumberInTheTable()
    {
        var names = Table.Split(' ');
        for (var i = 0; i < names.Length; i++)
        {
            Enum.GetName((InputKey)i).ShouldBe(names[i], $"value {i}");
        }

        Enum.GetValues<InputKey>().Length.ShouldBe(names.Length);
    }

    [Fact]
    public void ExistingValuesKeepTheirNumbers()
    {
        ((int)InputKey.None).ShouldBe(0);
        ((int)InputKey.Up).ShouldBe(1);
        ((int)InputKey.Down).ShouldBe(2);
        ((int)InputKey.Left).ShouldBe(3);
        ((int)InputKey.Right).ShouldBe(4);
    }
}
