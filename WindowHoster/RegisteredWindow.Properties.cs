using Get.EasyCSharp;
using WinWrapper.Windowing;
using System;
using System.ComponentModel;
using WinWrapper;
using System.Threading.Tasks;
namespace WindowHoster;

partial class RegisteredWindow
{
    public RegisteredWindowProperties Properties { get; }
}

public partial class RegisteredWindowProperties : INotifyPropertyChanged
{
    RegisteredWindow self;
    internal RegisteredWindowProperties(RegisteredWindow self)
    {
        this.self = self;
    }
    [AutoNotifyProperty(OnChanged = nameof(CropRegionChanged))]
    CropRegion _CropRegion;
    void CropRegionChanged()
    {
        ForceInvalidateCrop = true;
        self.CurrentController?.UpdatePosition();
    }
    internal bool ForceInvalidateCrop { get; set; }
    public event PropertyChangedEventHandler? PropertyChanged;


    [AutoNotifyProperty(OnChanged = nameof(OnActivateCropChanged))]
    bool _ActivateCrop = false;
    void OnActivateCropChanged()
    {
        if (!self.CompatablityMode.IsActivateCropAllowed && _ActivateCrop)
            throw new InvalidOperationException($"The current window has a compatability mode that does not allow cropping window");
        if (_ActivateCrop)
        {
            if (CompatablityMode.IsDwmBackdropSupported && self.IsValid)
                SetBackdrop = true;
        }
        else
            if (SetBackdrop)
                SetBackdrop = false;
    }

    [AutoNotifyProperty(OnChanged = nameof(OnBorderlessWindowChanged))]
    bool _BorderlessWindow = false;
    void OnBorderlessWindowChanged()
    {
        var borderless = _BorderlessWindow && self.IsValid;
        _ = self.RunWindowWork("Borderless", () =>
        {
            var window = self.Window;
            // Keep the window shown. Hiding it takes its focus away, and some games stop drawing properly without focus.
            const WindowStyles visible = (WindowStyles)0x10000000;
            window.Style = borderless
                ? WindowStyles.Popup | (window.Style & visible)
                : self.InitalStylingState.Style;
            self.ApplyFrameChange();
            self.CurrentController?.UpdatePosition();
        });
    }
    // private
    [Property(Visibility = GeneratorVisibility.Private, OnChanged = nameof(OnSetBackdropChange))]
    bool _SetBackdrop = false;
    void OnSetBackdropChange()
    {
        var setBackdrop = SetBackdrop;
        _ = self.RunWindowWork("Backdrop", () =>
        {
            var window = self.Window;
            if (setBackdrop)
            {
                window.DwmAttribute.Set(DwmWindowAttribute.SystemBackdropTypes, DwmSystemBackdropType.None);
                window.ExStyle |= WindowExStyles.Transparent;
            }
            else
            {
                window.DwmAttribute.Set(DwmWindowAttribute.SystemBackdropTypes, self.InitalStylingState.Backdrop);
                window.ExStyle = self.InitalStylingState.ExStyles;
                window.Region = null;
                // It can still need round corners
                ForceInvalidateCrop = true;
                self.CurrentController?.UpdatePosition();
            }
        });
    }
}
public record struct CropRegion(int Top, int Left, int Right, int Bottom);
