<template>
  <!-- Always dark on white with a wide margin, because some scanners can't read other colours -->
  <svg
    :aria-label="label"
    class="qr-code"
    role="img"
    shape-rendering="crispEdges"
    :viewBox="`0 0 ${code.size} ${code.size}`"
  >
    <rect fill="#fff" height="100%" width="100%" />
    <path :d="path" fill="#000" />
  </svg>
</template>

<script setup lang="ts">
  import { encode } from "uqr"

  const props = defineProps<{
    label: string
    // Encoded here in the page: it may hold a secret
    value: string
  }>()

  const code = computed(() => encode(props.value, { border: 4, ecc: "M" }))

  const path = computed(() => code.value.data
    .flatMap((row, y) => row.map((isDark, x) => isDark ? `M${x} ${y}h1v1h-1z` : ""))
    .join(""))
</script>

<style scoped>
  .qr-code {
    display: block;
    height: auto;
    max-width: 100%;
    width: 200px;
  }
</style>
