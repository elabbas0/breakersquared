#!/usr/bin/perl
# Pack the built demo (its two scenes, the truck prefabs, and everything generated for them) into one zip and
# attach it to a release of this repository, so that another machine or CI can fetch it instead of generating it.
# These files are not in Git: they are large, and the demo map is dressed by hand after it is generated, so it
# must be shipped as it stands, not rebuilt.
#
#   perl tools/assets/pack_demo.pl [version]      (run from the repository root; needs tar, and gh signed in)
#
# version defaults to 1: the release is tagged demo-assets-v<version>. Running it again with the same version
# replaces that release's zip. Bump the version in tools/assets/fetch_demo.pl to match when you publish a new one.
# Build first: Breaker > Menu > Build Main Menu Scene, Breaker > Maps > Demo 3 km, then save the scenes in Unity.
use strict;
use warnings;

my $version = shift // "1";
my $repo = "elabbas0/breakersquared";
my $tag = "demo-assets-v$version";
my $root = "Assets/_Project";
die "run from the repository root\n" unless -d $root;

my @need = ("$root/Scenes/MainMenu.unity", "$root/Scenes/Map_Demo.unity", "$root/Prefabs/Vehicles", "$root/Generated/Maps/Demo", "$root/Generated/Nature", "$root/Generated/Hauler");
my @missing = grep { !-e $_ } @need;
die "not built yet:\n  " . join("\n  ", @missing) . "\nBuild the main menu scene and the demo map from the Breaker menu, save, and run this again.\n" if @missing;

# Every asset goes with its .meta: scenes refer to assets by the id in it.
my @take = (
    "$root/Scenes.meta", "$root/Scenes/MainMenu.unity", "$root/Scenes/MainMenu.unity.meta", "$root/Scenes/Map_Demo.unity", "$root/Scenes/Map_Demo.unity.meta",
    "$root/Prefabs.meta", "$root/Prefabs",
    "$root/Generated.meta", "$root/Generated/Maps.meta", "$root/Generated/Maps/Demo.meta", "$root/Generated/Maps/Demo",
    "$root/Generated/Nature.meta", "$root/Generated/Nature", "$root/Generated/Hauler.meta", "$root/Generated/Hauler",
);
push @take, "$root/Generated/Menu.meta", "$root/Generated/Menu" if -d "$root/Generated/Menu";
@take = grep { -e $_ } @take;

my $zip = ($ENV{TEMP} // "/tmp") . "/demo-assets.zip";
unlink $zip;
my $wintar = ($ENV{SystemRoot} // "C:/Windows") . "/System32/tar.exe";      # Windows' own tar reads and writes zip; the tar that comes with Git does not
(-x $wintar ? system($wintar, "-a", "-cf", $zip, @take) : system("zip", "-r", "-q", $zip, @take)) == 0 or die "could not pack\n";
printf "Packed %.0f MB into %s\n", (-s $zip) / 1048576, $zip;

my $exists = system("gh release view $tag --repo $repo >" . ($^O eq "MSWin32" ? "NUL" : "/dev/null") . " 2>&1") == 0;
my @cmd = $exists
    ? ("gh", "release", "upload", $tag, $zip, "--repo", $repo, "--clobber")
    : ("gh", "release", "create", $tag, $zip, "--repo", $repo, "--target", "Development", "--title", "Demo assets v$version",
       "--notes", "The built demo: main menu and demo map scenes, truck prefabs and their generated assets. Fetch with: perl tools/assets/fetch_demo.pl");
system(@cmd) == 0 or die "could not publish (is gh signed in?). The zip is at $zip\n";
print "Published as release $tag.\n";
