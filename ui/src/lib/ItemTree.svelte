<!--
  @component
  An item and, indented below it, the items its conditions show for its answer.
-->
<script lang="ts">
    import { getMessages } from '@clorat/tarol-design';
    import ItemCard from './ItemCard.svelte';
    import ItemTree from './ItemTree.svelte';
    import { shows, type Given, type Item } from './checklist';

    const {
        item,
        answers,
        disabled,
        pending,
        errors,
        onanswer,
        onclear,
    }: {
        item: Item;
        answers: ReadonlyMap<string, Given>;
        disabled: boolean;
        pending: string | null;
        errors: Readonly<Record<string, string>>;
        onanswer: (item: Item, value: string, note: string | null) => void;
        onclear: (item: Item) => void;
    } = $props();
    const t = getMessages();
    const children = $derived(item.children.filter((c) => shows(item, c, answers)));
</script>

<li>
    <ItemCard
        {item}
        answer={answers.get(item.key)}
        {disabled}
        pending={pending === item.key}
        error={errors[item.key]}
        onanswer={(value: string, note: string | null) => {
            onanswer(item, value, note);
        }}
        onclear={() => {
            onclear(item);
        }}
    />
    {#if children.length > 0}
        <ul class="children" aria-label={t('run.conditionHint')}>
            {#each children as child (child.key)}
                <ItemTree item={child} {answers} {disabled} {pending} {errors} {onanswer} {onclear} />
            {/each}
        </ul>
    {/if}
</li>

<style>
    li {
        list-style: none;
    }
    .children {
        margin: 0.5rem 0 0 0.75rem;
        padding: 0 0 0 0.75rem;
        border-left: 3px dashed var(--t-color-border, #c4c9d0);
        display: flex;
        flex-direction: column;
        gap: 0.5rem;
    }
</style>
