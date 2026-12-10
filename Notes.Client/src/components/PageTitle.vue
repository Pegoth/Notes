<script setup lang="ts">
  defineOptions({
    render: () => null
  })

  const props = defineProps<{
    title: string
  }>()

  watch(() => props.title, newTitle => {
    const separatorIndex = document.title.lastIndexOf("|")
    const baseTitle = separatorIndex === -1 ? document.title : document.title.slice(Math.max(0, separatorIndex + 1)).trim()

    // The home page's title is the app name itself
    document.title = newTitle === baseTitle ? baseTitle : `${newTitle} | ${baseTitle}`
  }, { immediate: true })
</script>
