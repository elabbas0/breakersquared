#!/usr/bin/perl
# Compile the game's assemblies outside Unity, from the project files Unity generates, including source files that
# Unity has not picked up yet (the generated .csproj files only list what was there the last time Unity compiled).
#
#   perl tools/checkbuild/offunity.pl [suffix] [output dir]        (run from the repository root; needs the dotnet SDK)
#
# For every Breaker.*.csproj it writes a copy, Breaker.<name>.<suffix>.csproj, that also compiles any .cs file found
# under that assembly's folder and refers to the other copies instead of the originals; builds the editor assembly
# (which pulls in the rest); prints the errors, or "0 Error(s)"; and deletes the copies. The suffix (default "check")
# keeps two runs at once from treading on each other. Code under an #if for a package define Unity has not yet put
# in the project files (BREAKER_FMOD, say) is not compiled by this.
use strict;
use warnings;

my $suffix = shift // "check";
my $out = shift // ($ENV{TEMP} // "/tmp") . "/breaker-offunity-$suffix";
my %folder = (
    "Breaker.Core" => "Assets/_Project/Scripts/Core",
    "Breaker.Vehicle.Sim" => "Assets/_Project/Scripts/Vehicle/Sim",
    "Breaker.Vehicle" => "Assets/_Project/Scripts/Vehicle/Runtime",
    "Breaker.DebugTools" => "Assets/_Project/Scripts/DebugTools",
    "Breaker.Editor" => "Assets/_Project/Scripts/Editor",
);
die "run from the repository root (no Breaker.Editor.csproj here: open the project in Unity once)\n" unless -f "Breaker.Editor.csproj";

sub sources {
    my ($dir) = @_;
    my @found;
    opendir(my $d, $dir) or return ();
    for my $e (sort readdir $d) {
        next if $e =~ /^\./;
        my $p = "$dir/$e";
        if (-d $p) { push @found, sources($p); }
        elsif ($e =~ /\.cs$/) { push @found, $p; }
    }
    return @found;
}

my @made;
for my $name (sort keys %folder) {
    my $proj = "$name.csproj";
    next unless -f $proj;
    open(my $f, "<:raw", $proj) or die "$proj: $!";
    local $/;
    my $x = <$f>;
    close $f;
    my $extra = "";
    for my $src (sources($folder{$name})) {
        (my $win = $src) =~ s{/}{\\}g;
        $extra .= qq{<Compile Include="$win" />} if index($x, $win) < 0;
    }
    print "  $name: + ", scalar(() = $extra =~ /<Compile/g), " new source file(s)\n" if $extra;
    my $end = "</" . "Project>";
    my $at = rindex($x, $end);
    substr($x, $at, 0) = "<ItemGroup>$extra</ItemGroup>" if $extra && $at >= 0;
    for my $other (keys %folder) { $x =~ s/\Q$other\E\.csproj/$other.$suffix.csproj/g; }
    my $copy = "$name.$suffix.csproj";
    open(my $o, ">:raw", $copy) or die "$copy: $!";
    print $o $x;
    close $o;
    push @made, $copy;
}

my $log = `dotnet build Breaker.Editor.$suffix.csproj --nologo -v q -o "$out" 2>&1`;
unlink @made;
my %seen;
for my $line (split /\n/, $log) {
    next unless $line =~ /(Assets\S*\.cs\(\d+,\d+\)): (error \S+: .*?)(?: \[|$)/;
    print "$1: $2\n" unless $seen{"$1$2"}++;
}
my ($errors) = $log =~ /(\d+) Error\(s\)/;
print defined $errors ? "$errors Error(s)\n" : "the build did not run:\n" . substr($log, 0, 600) . "\n";
exit(($errors // 1) ? 1 : 0);
