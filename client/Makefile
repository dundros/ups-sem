# Makefile klienta Lodě (KIV/UPS) - obal nad "dotnet build" (potřeba .NET SDK 8.0)
CONFIG ?= Release

all:
	dotnet build LodeClient.csproj -c $(CONFIG) -o build

run: all
	dotnet build/LodeClient.dll

clean:
	rm -rf build bin obj

.PHONY: all run clean
