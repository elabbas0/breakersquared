#!/usr/bin/perl
# Download the built demo: the main menu and demo map scenes, the truck prefabs and everything generated for them.
# They are not in Git (large, and the map is dressed by hand): they are one zip on a release of this repository,
# made by tools/assets/pack_demo.pl.
#
#   perl tools/assets/fetch_demo.pl            (run from the repository root; needs curl and tar, both part of Windows)
#
# Files already there are overwritten: do not run it over scenes you have changed and not packed. Close Unity
# first, or let it reimport afterwards. Also needed for a build: fetch_sounds.pl and fetch_polyhaven.pl.
use strict;
use warnings;

my $repo = "elabbas0/breakersquared";
my $tag = "demo-assets-v1";
my $name = "demo-assets.zip";
die "run from the repository root\n" unless -d "Assets/_Project";

my $zip = ($ENV{TEMP} // "/tmp") . "/breaker-$name";
system("curl", "-fL", "--progress-bar", "-o", $zip, "https://github.com/$repo/releases/download/$tag/$name") == 0 && -s $zip
    or die "could not download $name from release $tag (has it been published with tools/assets/pack_demo.pl?)\n";
my $wintar = ($ENV{SystemRoot} // "C:/Windows") . "/System32/tar.exe";      # Windows' own tar reads and writes zip; the tar that comes with Git does not
(-x $wintar ? system($wintar, "-xf", $zip) : system("unzip", "-o", "-q", $zip)) == 0 or die "could not unpack $zip\n";
unlink $zip;
print "The demo scenes and prefabs are in place. Let Unity import them.\n";
