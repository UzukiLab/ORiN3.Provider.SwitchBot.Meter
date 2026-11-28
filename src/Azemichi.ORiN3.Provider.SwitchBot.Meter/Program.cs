using ORiN3.Provider.Core.AspNetCore;
using Azemichi.ORiN3.Provider.SwitchBot.Meter.O3Object.Root;

// Entry point in the same form as the public sample (GeoLibrary.ORiN3.Provider, MIT).
var builder = WebApplication.CreateBuilder(args);
new AspNetCoreInitHelper<SwitchBotMeterRootObject>().Execute(args, builder);
