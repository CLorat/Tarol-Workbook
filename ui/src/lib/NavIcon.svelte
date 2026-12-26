<!--
  @component
  A menu icon: a 24×24 outline drawn in the link's colour. Decorative: the link's text names it, so it is hidden from
  assistive technology. An unknown name draws nothing.
-->
<script lang="ts">
    const { name }: { name: string } = $props();
    const paths: Readonly<Record<string, string>> = {
        // a play button in a circle: start a checklist
        start: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18zM10 8.5v7l6-3.5z',
        // a clipboard with ticks: a run being filled in
        run: 'M9 4h6v3H9zM7 5.5H5.5V21h13V5.5H17M8.5 12l1.5 1.5l3-3M8.5 17l1.5 1.5l3-3M15 13h1.5M15 18h1.5',
        // a page with lines: a checklist
        checklist: 'M6 3h9l4 4v14H6zM15 3v4h4M9 11h7M9 15h7M9 19h4',
        // bullets with lines: the value lists
        lists: 'M5 6h.01M5 12h.01M5 18h.01M9 6h10M9 12h10M9 18h10',
        // a flask: the test runs IT asks for
        test: 'M9 3h6M10 3v6l-5 9.5A1.7 1.7 0 0 0 6.5 21h11a1.7 1.7 0 0 0 1.5-2.5L14 9V3M7.5 15h9',
        // two sliders: the technical settings
        settings:
            'M4 8h8M18 8h2M4 16h2M12 16h8M15 5.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 0 0 0-5zM9 13.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 0 0 0-5z',
        // an arrow out of a door, and into one
        signout: 'M14 4H5v16h9M10 12h10M16.5 8.5L20 12l-3.5 3.5',
        signin: 'M10 4h9v16h-9M4 12h10M10.5 8.5L14 12l-3.5 3.5',
    };
</script>

{#if paths[name]}
    <svg
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="1.75"
        stroke-linecap="round"
        stroke-linejoin="round"
        aria-hidden="true"
        focusable="false"
    >
        <path d={paths[name]} />
    </svg>
{/if}
