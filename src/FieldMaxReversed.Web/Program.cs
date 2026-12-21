using FieldMaxReversed.Devices;
using FieldMaxReversed.Transport.WinUsb;
using FieldMaxReversed.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// Device sources feeding the dropdown:
//   - N simulated meters (configurable; keeps the UI usable without hardware)
//   - every COM port (serial / USB-CDC links)
//   - FieldMaxII meters attached over WinUSB (VID_0D4D&PID_0033)
int simulatedCount = builder.Configuration.GetValue("FieldMax:SimulatedCount", 2);
builder.Services.AddSingleton<IFieldMaxDeviceSource>(new SimulatedDeviceSource(simulatedCount));
builder.Services.AddSingleton<IFieldMaxDeviceSource, SerialPortDeviceSource>();
builder.Services.AddSingleton<IFieldMaxDeviceSource, WinUsbDeviceSource>();

// One shared session (the connected FieldMaxDevice + last reading/state).
builder.Services.AddSingleton<FieldMaxSession>();

Observeability.AddOpenTelemetry(builder.Services);

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();
app.UseRouting();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();