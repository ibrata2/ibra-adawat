using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

namespace Adawat.App;

/// <summary>
/// Rounded check boxes and drop-downs in the app's own colours, replacing the grey Windows 7-style ones in every window
/// (Settings, the tool windows, the main window). Added to the application's resources at start-up.
/// </summary>
public static class ModernControls
{
    private static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

    private static string Hex(Brush brush, Color fallback) => brush is SolidColorBrush solid ? Hex(solid.Color) : Hex(fallback);

    public static ResourceDictionary Make()
    {
        var dark = Theme.IsDark;
        var accent = Hex(Theme.AccentColor);
        var ink = Hex(Theme.Ink, dark ? Colors.White : Colors.Black);
        var muted = Hex(Theme.Muted, Colors.Gray);
        var hair = Hex(Theme.Hairline, Color.FromArgb(0x22, 0, 0, 0));
        var field = dark ? "#FF2A2A2E" : "#FFFFFFFF";
        var hover = dark ? "#FF34343A" : "#FFF3F3F5";
        var popup = dark ? "#FF26262A" : "#FFFDFDFD";
        var soft = Hex(Color.FromArgb(0x30, Theme.AccentColor.R, Theme.AccentColor.G, Theme.AccentColor.B));

        var xaml = $$$"""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style TargetType="CheckBox">
    <Setter Property="Foreground" Value="{{{ink}}}"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="CheckBox">
          <Grid Background="Transparent">
            <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Border x:Name="box" Width="18" Height="18" CornerRadius="5" BorderThickness="1.5" BorderBrush="{{{muted}}}" Background="{{{field}}}" VerticalAlignment="Center">
              <Path x:Name="mark" Data="M3.5,7.8 L6.6,10.8 L12,4.6" Stroke="White" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round"
                    StrokeLineJoin="Round" Visibility="Collapsed" FlowDirection="LeftToRight"/>
            </Border>
            <ContentPresenter Grid.Column="1" Margin="9,0,0,0" VerticalAlignment="Center" RecognizesAccessKey="True"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="{{{accent}}}"/></Trigger>
            <Trigger Property="IsChecked" Value="True">
              <Setter TargetName="box" Property="Background" Value="{{{accent}}}"/>
              <Setter TargetName="box" Property="BorderBrush" Value="{{{accent}}}"/>
              <Setter TargetName="mark" Property="Visibility" Value="Visible"/>
            </Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBoxItem">
    <Setter Property="Foreground" Value="{{{ink}}}"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBoxItem">
          <Border x:Name="bd" CornerRadius="6" Padding="10,6" Margin="0,1" Background="Transparent">
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="bd" Property="Background" Value="{{{hover}}}"/></Trigger>
            <Trigger Property="IsSelected" Value="True">
              <Setter TargetName="bd" Property="Background" Value="{{{soft}}}"/>
              <Setter Property="Foreground" Value="{{{accent}}}"/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType="ComboBox">
    <Setter Property="Foreground" Value="{{{ink}}}"/>
    <Setter Property="MinHeight" Value="32"/>
    <Setter Property="Cursor" Value="Hand"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ComboBox">
          <Grid>
            <ToggleButton x:Name="toggle" Focusable="False" ClickMode="Press"
                          IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border x:Name="bd" CornerRadius="8" Background="{{{field}}}" BorderBrush="{{{hair}}}" BorderThickness="1">
                    <TextBlock Text="&#xE70D;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="10" Foreground="{{{muted}}}"
                               HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,11,0"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="BorderBrush" Value="{{{accent}}}"/></Trigger>
                    <Trigger Property="IsChecked" Value="True"><Setter TargetName="bd" Property="BorderBrush" Value="{{{accent}}}"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible="False" Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                              Margin="12,0,30,0" VerticalAlignment="Center" HorizontalAlignment="Left"/>
            <Popup x:Name="PART_Popup" Placement="Bottom" IsOpen="{TemplateBinding IsDropDownOpen}" AllowsTransparency="True" Focusable="False" PopupAnimation="Fade">
              <Border Background="{{{popup}}}" BorderBrush="{{{hair}}}" BorderThickness="1" CornerRadius="10" Margin="0,4,0,0" Padding="4"
                      MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="{TemplateBinding MaxDropDownHeight}">
                <ScrollViewer VerticalScrollBarVisibility="Auto"><ItemsPresenter KeyboardNavigation.DirectionalNavigation="Contained"/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.5"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>
""";
        var dictionary = (ResourceDictionary)XamlReader.Parse(xaml);
        return dictionary;
    }

    /// <summary>Adds the styles to the running application (and to the snapshot app), once.</summary>
    public static void Install(Application app)
    {
        try { app.Resources.MergedDictionaries.Add(Make()); }
        catch (Exception e) { Log.Write("modern controls: " + e.Message); }
    }
}
