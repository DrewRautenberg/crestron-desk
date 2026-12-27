using Desk;
using Xunit;

public class JoinsTests
{
    [Theory]
    [InlineData(1u, 1)]
    [InlineData(2u, 2)]
    public void Source_buttons_map_to_source_numbers(uint join, int expected)
    {
        Assert.True(Joins.TrySource(join, sourceCount: 2, out int source));
        Assert.Equal(expected, source);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]     // a third button, with only two sources
    [InlineData(9u)]     // None
    [InlineData(31u)]    // a manual video button
    public void Other_joins_are_not_source_buttons(uint join)
    {
        Assert.False(Joins.TrySource(join, sourceCount: 2, out _));
    }

    [Theory]
    [InlineData(61u, 1)]
    [InlineData(66u, 6)]
    public void Scene_buttons_map_to_scene_numbers(uint join, int expected)
    {
        Assert.True(Joins.TryScene(join, sceneCount: 6, out int scene));
        Assert.Equal(expected, scene);
    }

    [Theory]
    [InlineData(60u)]
    [InlineData(67u)]    // a seventh button, with only six scenes
    [InlineData(1u)]
    public void Other_joins_are_not_scene_buttons(uint join)
    {
        Assert.False(Joins.TryScene(join, sceneCount: 6, out _));
    }

    [Theory]
    [InlineData(31u, 1)]
    [InlineData(34u, 4)]
    [InlineData(35u, 0)]   // None
    public void Left_monitor_buttons_map_to_hdmi_inputs(uint join, int expected)
    {
        Assert.True(Joins.TryManualVideo(join, Joins.LeftVideoSelectBase, Joins.LeftVideoNone, out int input));
        Assert.Equal(expected, input);
    }

    [Theory]
    [InlineData(41u, 1)]
    [InlineData(44u, 4)]
    [InlineData(45u, 0)]
    public void Right_monitor_buttons_map_to_hdmi_inputs(uint join, int expected)
    {
        Assert.True(Joins.TryManualVideo(join, Joins.RightVideoSelectBase, Joins.RightVideoNone, out int input));
        Assert.Equal(expected, input);
    }

    [Theory]
    [InlineData(30u)]
    [InlineData(36u)]
    [InlineData(41u)]   // a right monitor button is not a left one
    [InlineData(1u)]
    public void Other_joins_are_not_left_monitor_buttons(uint join)
    {
        Assert.False(Joins.TryManualVideo(join, Joins.LeftVideoSelectBase, Joins.LeftVideoNone, out _));
    }

    [Fact]
    public void Panel_button_ranges_do_not_overlap()
    {
        // Every press join the program acts on, by meaning. A join in two lists would trigger two actions.
        var seen = new System.Collections.Generic.Dictionary<uint, string>();
        void Claim(uint join, string what)
        {
            Assert.False(seen.ContainsKey(join), $"join {join} is both {(seen.ContainsKey(join) ? seen[join] : "")} and {what}");
            seen[join] = what;
        }
        for (uint n = 0; n < 4; n++) Claim(Joins.SourceSelectBase + n, "source");
        Claim(Joins.None, "none");
        Claim(Joins.Refresh, "refresh");
        for (uint n = 0; n < Joins.VideoInputCount; n++) Claim(Joins.LeftVideoSelectBase + n, "left video");
        Claim(Joins.LeftVideoNone, "left none");
        for (uint n = 0; n < Joins.VideoInputCount; n++) Claim(Joins.RightVideoSelectBase + n, "right video");
        Claim(Joins.RightVideoNone, "right none");
        Claim(Joins.AutoSwitchToggle, "auto-switch toggle");
        for (uint n = 0; n < Joins.MaxScenes; n++) Claim(Joins.SceneSelectBase + n, "scene");
    }
}
