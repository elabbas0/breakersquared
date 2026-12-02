#!/usr/bin/perl
# Have the open Unity editor do one of this project's jobs, and wait for it (see Assets/_Project/Scripts/Editor/EditorRemote.cs).
#
#   perl tools/checkbuild/unity.pl rebuild-demo
#   perl tools/checkbuild/unity.pl build-demo
#   perl tools/checkbuild/unity.pl shot hut_inside Hut 0 1.6 -1.2 20 5
#
# Run from the repository root with the project open in Unity and not playing. If scripts have changed since Unity
# last compiled, this waits for it to compile first (Unity only notices changed files when its window has focus).
# Prints what the editor reported; exits 1 if it failed or did not answer in ten minutes.
use strict;
use warnings;

die "usage: unity.pl <command> [arguments]\n" unless @ARGV;
my $command = join(" ", @ARGV);
my ($cmd, $res) = ("Library/BreakerCommand.txt", "Library/BreakerCommand.result");
die "run from the repository root\n" unless -d "Library";

sub newest {
    my ($dir) = @_;
    my $t = 0;
    opendir(my $d, $dir) or return 0;
    for my $e (readdir $d) {
        next if $e =~ /^\./;
        my $p = "$dir/$e";
        if (-d $p) { my $n = newest($p); $t = $n if $n > $t; }
        elsif ($e =~ /\.cs$/) { my $m = (stat $p)[9]; $t = $m if $m > $t; }
    }
    return $t;
}

# Wait until the compiled assemblies are newer than the sources they come from.
my %built = ("Assets/_Project/Scripts/Editor" => "Library/ScriptAssemblies/Breaker.Editor.dll",
             "Assets/_Project/Scripts/Vehicle" => "Library/ScriptAssemblies/Breaker.Vehicle.dll",
             "Assets/_Project/Scripts/Core" => "Library/ScriptAssemblies/Breaker.Core.dll");
my $said = 0;
sub stale { for my $src (keys %built) { return 1 if newest($src) > ((stat $built{$src})[9] // 0); } return 0; }
if (stale()) {
    # Ask the editor to look at the files: it does not by itself while its window is behind others.
    unlink $res;
    if (open(my $o, ">", $cmd)) { print $o "refresh"; close $o; }
    for (my $waited = 0; $waited < 20 && !-f $res; $waited += 1) { sleep 1; }
    unlink $cmd;
}
for (my $waited = 0; $waited < 600; $waited += 3) {
    my $stale = 0;
    for my $src (keys %built) { $stale = 1 if newest($src) > ((stat $built{$src})[9] // 0); }
    last unless $stale;
    print "waiting for Unity to compile (click into its window)...\n" unless $said++;
    sleep 3;
}
# ...and until the editor has loaded what it compiled: until then the old code is still the one listening.
for (my $waited = 0; $waited < 180; $waited += 2) {
    my $compiled = 0;
    for my $dll (values %built) { my $m = (stat $dll)[9] // 0; $compiled = $m if $m > $compiled; }
    last if ((stat "Library/BreakerCommand.loaded")[9] // 0) >= $compiled;
    sleep 2;
}
sleep 2 if $said;

unlink $res;
open(my $o, ">", $cmd) or die "$cmd: $!";
print $o $command;
close $o;
for (my $waited = 0; $waited < 600; $waited += 2) {
    if (-f $res) {
        sleep 1;
        open(my $h, "<", $res) or die;
        my $line = <$h>;
        close $h;
        print $line;
        exit($line =~ /: ok/ ? 0 : 1);
    }
    sleep 2;
}
print "Unity did not answer (is the project open, and not playing?)\n";
exit 1;
