#!/usr/bin/perl
# Download the sounds that are not kept in the repository: the FMOD banks the engines play from
# (Assets/StreamingAssets/Banks) and the recorded clips for cab, doors, tyres and so on
# (Assets/_Project/Audio/Vehicles/Hauler/Local). They are one zip attached to a release of this repository.
#
#   perl tools/assets/fetch_sounds.pl            (run from the repository root; needs curl and tar, both part of Windows)
#
# If the repository is private, set GH_TOKEN to a token that can read it first. Run it again after a new sounds
# release (change $tag below); files already there are overwritten. Then let Unity import and rebuild the scenes.
use strict;
use warnings;

my $repo = "elabbas0/breakersquared";
my $tag = "sounds-v1";
my $name = "sounds.zip";
die "run from the repository root\n" unless -d "Assets/_Project";

my $zip = ($ENV{TEMP} // "/tmp") . "/breaker-$name";
my $token = $ENV{GH_TOKEN} // $ENV{GITHUB_TOKEN} // "";
my $ok = 0;
if ($token eq "") {
    $ok = system("curl", "-fL", "--progress-bar", "-o", $zip, "https://github.com/$repo/releases/download/$tag/$name") == 0;
} else {
    # A private repository gives its release files only through the API, by the file's number.
    my $json = `curl -fsSL -H "Authorization: Bearer $token" -H "Accept: application/vnd.github+json" https://api.github.com/repos/$repo/releases/tags/$tag`;
    my ($id) = $json =~ /"url":\s*"https:\/\/api\.github\.com\/repos\/\Q$repo\E\/releases\/assets\/(\d+)"[^{}]*?"name":\s*"\Q$name\E"/s;
    die "no $name in release $tag (or the token cannot read it)\n" unless $id;
    $ok = system("curl", "-fL", "--progress-bar", "-o", $zip, "-H", "Authorization: Bearer $token", "-H", "Accept: application/octet-stream",
                 "https://api.github.com/repos/$repo/releases/assets/$id") == 0;
}
die "could not download $name from release $tag" . ($token eq "" ? " (if the repository is private, set GH_TOKEN)" : "") . "\n" unless $ok && -s $zip;
my $wintar = ($ENV{SystemRoot} // "C:/Windows") . "/System32/tar.exe";      # Windows' own tar reads and writes zip; the tar that comes with Git does not
(-x $wintar ? system($wintar, "-xf", $zip) : system("unzip", "-o", "-q", $zip)) == 0 or die "could not unpack $zip\n";
unlink $zip;
print "Sounds are in place. Let Unity import them, then rebuild the scenes from the Breaker menu.\n";
