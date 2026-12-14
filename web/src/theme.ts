import { createTheme, type MantineColorsTuple } from '@mantine/core'

// Estilo sobrio: blanco, negro, acero y un solo acento rojo para el dinero que importa.

// Escala de grises acero: el primario es el negro (botones principales), no un color de marca.
const ink: MantineColorsTuple = [
  '#f3f5f6', '#e4e8eb', '#d5dbe0', '#b9c1c8', '#98a2ac',
  '#77828d', '#5b6570', '#3e4750', '#252b31', '#121518',
]

// Fondo nocturno del modo oscuro (Mantine usa dark[7] como fondo del body).
const dark: MantineColorsTuple = [
  '#c9cfd4', '#aab2b9', '#8a939b', '#5f676f', '#3a4147',
  '#2a3035', '#1f2428', '#16191c', '#111316', '#0b0d0f',
]

const accent: MantineColorsTuple = [
  '#ffeceb', '#ffd6d3', '#fbaba5', '#f77e74', '#f3574b',
  '#f03f31', '#e8251a', '#cf1d13', '#b9150e', '#a20807',
]

export const theme = createTheme({
  primaryColor: 'ink',
  primaryShade: { light: 9, dark: 1 },
  autoContrast: true,
  colors: { ink, dark, accent },
  fontFamily: 'Inter, system-ui, -apple-system, "Segoe UI", Roboto, sans-serif',
  headings: {
    fontFamily: '"Inter Tight", Inter, system-ui, sans-serif',
    fontWeight: '700',
  },
  defaultRadius: 'md',
  cursorType: 'pointer',
  components: {
    Button: { defaultProps: { fw: 600 } },
  },
})
