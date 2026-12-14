import { AppShell, Container, Group, Text, UnstyledButton } from '@mantine/core'
import { NavLink, Route, Routes } from 'react-router'
import { OrdersPage } from './orders/OrdersPage'
import { ProductsPage } from './products/ProductsPage'

const links = [
  { to: '/', label: 'Productos' },
  { to: '/orders', label: 'Órdenes' },
]

export default function App() {
  return (
    <AppShell header={{ height: 60 }} padding="md">
      {/* Banda negra en ambos temas: es la marca de la app. */}
      <AppShell.Header bg="#121518" c="white" withBorder={false}>
        <Container size="lg" h="100%">
          <Group h="100%" justify="space-between" wrap="nowrap">
            <Text ff="heading" fw={700} fz={{ base: 17, sm: 20 }} style={{ whiteSpace: 'nowrap' }}>
              Órdenes de pago
            </Text>
            <Group gap={4} wrap="nowrap">
              {links.map((link) => (
                <UnstyledButton
                  key={link.to}
                  component={NavLink}
                  to={link.to}
                  end
                  className="nav"
                >
                  {link.label}
                </UnstyledButton>
              ))}
            </Group>
          </Group>
        </Container>
      </AppShell.Header>
      <AppShell.Main>
        <Container size="lg" py="md">
          <Routes>
            <Route path="/" element={<ProductsPage />} />
            <Route path="/orders" element={<OrdersPage />} />
          </Routes>
        </Container>
      </AppShell.Main>
    </AppShell>
  )
}
