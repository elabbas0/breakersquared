#!/usr/bin/perl
# Fetch the nature assets the map generator uses from Poly Haven (https://polyhaven.com). Everything on Poly Haven
# is CC0: free for any use, no attribution required (we credit it anyway, in CREDITS.md beside the files).
#
#   perl tools/assets/fetch_polyhaven.pl            (run from the repository root; needs curl)
#
# Files land in Assets/_Project/ThirdParty/PolyHaven/{Textures,Foliage,Models}/<id>/ and are skipped if already there.
# The 1k versions are taken throughout: terrain layers tile every few metres, so 1k is about 4 mm a texel.
use strict;
use warnings;
use JSON::PP;

my $root = "Assets/_Project/ThirdParty/PolyHaven";
my $agent = "breaker-map-tool/1.0";
die "run from the repository root\n" unless -d "Assets/_Project";

# Tiling materials: colour, normal (OpenGL convention, which is Unity's), and AO/roughness/metal packed in one.
my @textures = qw(forrest_ground_01 forest_ground_04 leafy_grass brown_mud_dry brown_mud_leaves_01 rock_face_03
                  gravelly_sand asphalt_02 brown_mud_03 pine_bark bark_brown_02 bark_willow
                  weathered_planks weathered_brown_planks green_rough_planks raw_plank_wall corrugated_iron_02
                  rusty_corrugated_iron rusty_metal_02 concrete_wall_006 red_brick_03 hessian_380);
# Foliage atlases only (the tree models themselves are film assets of several million polygons).
my %foliage = (
    fir_tree_01     => 'twig_(diff|alpha|nor_gl)',
    pine_tree_01    => 'twig_(diff|nor_gl)',
    tree_small_02   => 'leaves_(diff|alpha|nor_gl)',
    grass_medium_01 => '_(diff|alpha)_',
);
# Small models used as they are.
my @models = qw(fern_02 shrub_03 rock_07 rock_09 rock_moss_set_01 tree_stump_01 dry_branches_medium_01);

sub sh { my @c = @_; system(@c) == 0 or warn "failed: @c\n"; }
sub api {
    my ($id) = @_;
    my $json = `curl -sS -A "$agent" "https://api.polyhaven.com/files/$id"`;
    my $j = eval { decode_json($json) };
    die "no file list for $id\n" unless ref $j eq 'HASH';
    return $j;
}
sub get {
    my ($url, $path) = @_;
    return if -s $path;
    (my $dir = $path) =~ s{/[^/]+$}{};
    sh("mkdir", "-p", $dir);
    print "  $path\n";
    sh("curl", "-sS", "-A", $agent, "-o", $path, $url);
}

my @credits;
for my $id (@textures) {
    my $j = api($id);
    # Displacement is the height of the surface: the terrain blends its layers by it (gravel in the cracks of rock, mud in the low spots).
    for my $map (qw(Diffuse nor_gl arm Displacement)) {
        my $f = $j->{$map}{'1k'}{jpg} or next;
        (my $name = $f->{url}) =~ s{.*/}{};
        get($f->{url}, "$root/Textures/$id/$name");
    }
    push @credits, "| $id | texture | https://polyhaven.com/a/$id |";
}
for my $id (sort keys %foliage) {
    my $inc = api($id)->{fbx}{'1k'}{fbx}{include} || {};
    for my $rel (sort keys %$inc) {
        next unless $rel =~ /$foliage{$id}/;
        (my $name = $rel) =~ s{.*/}{};
        get($inc->{$rel}{url}, "$root/Foliage/$id/$name");
    }
    push @credits, "| $id | foliage textures of the model | https://polyhaven.com/a/$id |";
}
for my $id (@models) {
    my $f = api($id)->{fbx}{'1k'}{fbx} or next;
    (my $name = $f->{url}) =~ s{.*/}{};
    get($f->{url}, "$root/Models/$id/$name");
    for my $rel (sort keys %{ $f->{include} || {} }) { get($f->{include}{$rel}{url}, "$root/Models/$id/$rel"); }
    push @credits, "| $id | model | https://polyhaven.com/a/$id |";
}

open(my $c, ">", "$root/CREDITS.md") or die;
print $c "# Poly Haven assets\n\nAll of these are from [Poly Haven](https://polyhaven.com) and are licensed CC0 (public domain).\n";
print $c "Fetched by `tools/assets/fetch_polyhaven.pl`; the 1k versions.\n\n| Asset | Used as | Page |\n|---|---|---|\n";
print $c "$_\n" for @credits;
close $c;
print "done: ", scalar(@credits), " assets under $root\n";
